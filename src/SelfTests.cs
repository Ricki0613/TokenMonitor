using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Security.AccessControl;
using System.Security.Principal;

namespace TokenMonitor {
    public static class SelfTests {
        public static int Run(string report) {
            var passed=new List<string>();var failed=new List<string>();
            Action<string,Action> check=(name,body)=>{try{body();passed.Add(name);}catch(Exception e){failed.Add(name+": "+e.Message);}};
            check("Legacy DPAPI entropy formats remain readable",()=>{
                foreach(string purpose in new[]{"TokenMonitor.DeepSeek.v1","TokenMonitor.OpenAI.v2",null}) {
                    byte[] data=System.Text.Encoding.UTF8.GetBytes("legacy-test-data");
                    byte[] entropy=purpose==null?null:System.Text.Encoding.UTF8.GetBytes(purpose);
                    byte[] cipher=System.Security.Cryptography.ProtectedData.Protect(data,entropy,System.Security.Cryptography.DataProtectionScope.CurrentUser);
                    var store=new DpapiStore(()=>"unused",purpose);Assert(store.DecodeText(cipher)=="legacy-test-data");
                }
            });
            check("Version and user agent match assembly",()=>{Assert(AppInfo.DisplayVersion=="4.1.2"&&AppInfo.UserAgent=="TokenMonitor/4.1.2");});
            check("GPT uses server windows and remaining percentages",()=>{
                var s=GptSnapshot.Parse(Json.Read("{\"rateLimits\":{\"primary\":{\"usedPercent\":28,\"windowDurationMins\":300,\"resetsAt\":1791360748},\"secondary\":{\"usedPercent\":61,\"windowDurationMins\":10080}}}"));
                Assert(s.Groups[0].Windows[0].Remaining==72&&s.Groups[0].Windows[1].Remaining==39);
                Assert(s.Groups[0].Windows[0].Label=="5 小时额度"&&s.Groups[0].Windows[1].Label=="每周额度");
                Assert(s.Groups[0].Windows[0].Reset.Value.ToUnixTimeSeconds()==1791360748);
            });
            check("Multi-bucket response takes precedence without duplicate legacy bucket",()=>{
                var s=GptSnapshot.Parse(Json.Read("{\"rateLimits\":{\"primary\":{\"usedPercent\":99}},\"rateLimitsByLimitId\":{\"codex_other\":{\"primary\":{\"usedPercent\":12,\"windowDurationMins\":15}},\"codex\":{\"secondary\":{\"usedPercent\":5,\"windowDurationMins\":10080}}}}"));
                Assert(s.Groups.Count==2&&s.Groups[0].Id=="codex"&&s.Groups[0].Windows[0].Remaining==95&&s.Groups[1].Windows[0].Label=="15 分钟额度");
            });
            check("Missing percentages and reset times stay unknown",()=>{
                var s=GptSnapshot.Parse(Json.Read("{\"rateLimits\":{\"primary\":{},\"secondary\":null}}"));
                Assert(s.Groups[0].Windows.Count==1&&!s.Groups[0].Windows[0].Remaining.HasValue&&!s.Groups[0].Windows[0].Reset.HasValue);
            });
            check("Unavailable GPT data is not reported as zero usage",()=>{
                bool thrown=false;try{GptSnapshot.Parse(Json.Read("{}"));}catch(InvalidDataException){thrown=true;}Assert(thrown);
            });
            check("Over-quota stays at zero remaining",()=>{
                var s=GptSnapshot.Parse(Json.Read("{\"rateLimits\":{\"primary\":{\"usedPercent\":102}}}"));Assert(s.Groups[0].Windows[0].Remaining==0);
            });
            check("DeepSeek preserves CNY and USD precision independently",()=>{
                var s=DeepSnapshot.Parse(Json.Read("{\"is_available\":true,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"51.7801\",\"granted_balance\":\"1.00\",\"topped_up_balance\":\"50.7801\"},{\"currency\":\"USD\",\"total_balance\":\"0.10\",\"granted_balance\":\"0\",\"topped_up_balance\":\"0.10\"}]}"));
                Assert(s.Balances.Count==2&&s.Balances[0].Total==51.7801m&&s.Balances[0].Format(s.Balances[0].Total)=="¥51.7801"&&s.Balances[1].Format(0.1m)=="$0.10");
            });
            check("Malformed DeepSeek balance is rejected, not coerced to zero",()=>{
                bool thrown=false;try{DeepSnapshot.Parse(Json.Read("{\"is_available\":true,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"bad\"}]}"));}catch(InvalidDataException){thrown=true;}Assert(thrown);
            });
            check("DeepSeek insufficient balance status is preserved",()=>{
                var s=DeepSnapshot.Parse(Json.Read("{\"is_available\":false,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"0\",\"granted_balance\":\"0\",\"topped_up_balance\":\"0\"}]}"));Assert(!s.Available&&s.Balances[0].Total==0);
            });
            check("Beijing display timezone is independent of PC timezone",()=>Assert(UI.China(new DateTimeOffset(2026,10,7,0,0,0,TimeSpan.Zero)).Hour==8));
            check("Reset credits preserve known zero and unknown, reject fractional counts",()=>{
                Assert(GptSnapshot.Parse(Json.Read("{\"rateLimits\":{},\"rateLimitResetCredits\":{\"availableCount\":0}}" )).ResetCredits==0);
                Assert(!GptSnapshot.Parse(Json.Read("{\"rateLimits\":{},\"rateLimitResetCredits\":{\"availableCount\":1.5}}" )).ResetCredits.HasValue);
                Assert(!GptSnapshot.Parse(Json.Read("{\"rateLimits\":{}}" )).ResetCredits.HasValue);
            });
            check("Official reset outcomes distinguish redeemed, ineligible and no-credit",()=>{
                foreach(var outcome in new[]{"reset","alreadyRedeemed","nothingToReset","noCredit"})
                    Assert(ResetResult.Parse(Json.Read("{\"outcome\":\""+outcome+"\"}")).Success==(outcome=="reset"||outcome=="alreadyRedeemed"));
                bool rejected=false;try{ResetResult.Parse(Json.Read("{}"));}catch(ProviderException){rejected=true;}Assert(rejected);
            });
            check("Failed preference save prevents any reset request",()=>{
                var p=new Preferences();int sent=0;bool failedSave=false;
                try {new ResetRedemption(p,key=>{sent++;return Task.FromResult(ResetResult.Parse(Json.Read("{\"outcome\":\"reset\"}")));},()=>{throw new IOException();}).Redeem().GetAwaiter().GetResult();}
                catch(IOException){failedSave=true;}
                Assert(failedSave&&sent==0&&p.PendingResetKey==null);
            });
            check("Completion save failure retains original idempotency key",()=>{
                var p=new Preferences();string sentKey=null;int saves=0;
                try {new ResetRedemption(p,key=>{sentKey=key;return Task.FromResult(ResetResult.Parse(Json.Read("{\"outcome\":\"reset\"}")));},()=>{if(++saves==2)throw new IOException();}).Redeem().GetAwaiter().GetResult();}catch(IOException){}
                Assert(sentKey!=null&&p.PendingResetKey==sentKey);
            });
            OpenAiUsageTests.Run(check);
            UpdateTests.Run(check);
            HistoryUpdateTests.Run(check);
            DeepSeekHarnessTests.Run(check);
            var saved=Paths.Root;var temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)),"test-data-"+Guid.NewGuid().ToString("N"));
            var savedData=Paths.TestDataDirectory;
            Directory.CreateDirectory(temp);Paths.Root=Path.Combine(temp,"program");Paths.TestDataDirectory=Path.Combine(temp,"user-data");
            try {
                check("DPAPI credential round-trip and no plaintext at rest",()=>{
                    string fake="sk-test-only-not-a-real-secret";SecretStore.Save(fake);Assert(SecretStore.Read()==fake);
                    Assert(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Paths.Key)).Contains(fake));
                });
                check("OpenAI credentials encrypt both ordinary and admin keys with no plaintext at rest",()=>{
                    var connection=new OpenAiConnection {ApiKey="sk-test-only-openai-api",AdminKey="sk-admin-test-only-openai-admin",ApiKeyId="key_test_openai"};
                    OpenAiSecretStore.Save(connection);var restored=OpenAiSecretStore.Read();
                    Assert(restored.ApiKey==connection.ApiKey&&restored.AdminKey==connection.AdminKey&&restored.ApiKeyId==connection.ApiKeyId);
                    string encrypted=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Paths.OpenAiKey));
                    Assert(!encrypted.Contains(connection.ApiKey)&&!encrypted.Contains(connection.AdminKey));
                    new Preferences().Save();
                    Assert(!File.ReadAllText(Paths.Preferences).Contains(connection.ApiKey));
                });
                check("OpenAI login-only credential can persist without reporting usage",()=>{
                    OpenAiSecretStore.Save(new OpenAiConnection {ApiKey="sk-test-only-openai-login"});
                    var restored=OpenAiSecretStore.Read();Assert(restored.AdminKey==null&&restored.ApiKeyId==null);
                });
                check("OpenAI invalid secret or key-ID saves preserve existing credentials",()=>{
                    OpenAiSecretStore.Save(new OpenAiConnection {ApiKey="sk-test-only-openai-existing"});byte[] existing=File.ReadAllBytes(Paths.OpenAiKey);
                    foreach(var invalid in new[]{new OpenAiConnection {ApiKey="bad"},new OpenAiConnection {ApiKey="sk-admin-test-only-wrong-login"},new OpenAiConnection {ApiKey="sk-test-only-openai-existing",ApiKeyId="sk-not-an-id"}}) {
                        bool rejected=false;try {OpenAiSecretStore.Save(invalid);}catch(ArgumentException){rejected=true;}
                        Assert(rejected&&existing.SequenceEqual(File.ReadAllBytes(Paths.OpenAiKey)));
                    }
                });
                check("Visibility and positions persist across restart",()=>{
                    var p=new Preferences {Gpt=false,Deep=true,Interval=60,GptX=122,GptY=55};p.Save();var restored=Preferences.Load();Assert(!restored.Gpt&&restored.Deep&&restored.Interval==60&&restored.GptX==122);
                });
                check("Version 1.0 settings migrate without changing positions or visibility",()=>{
                    Directory.CreateDirectory(Paths.Data);File.WriteAllText(Paths.Preferences,"{\"Gpt\":false,\"Deep\":true,\"Interval\":60,\"GptX\":122,\"GptY\":55}");
                    var p=Preferences.Load();Assert(!p.Gpt&&p.Deep&&p.GptX==122&&p.Appearance=="system"&&p.GptWidth==368&&p.GptAutoHeight&&!p.OpenAi&&p.OpenAiWidth==368&&p.OpenAiAutoHeight);
                });
                check("OpenAI visibility and geometry persist independently across restart",()=>{
                    new Preferences {OpenAi=true,OpenAiWidth=660,OpenAiHeight=280,OpenAiAutoHeight=false,OpenAiX=25,OpenAiY=46,Gpt=false,Deep=false}.Save();
                    var p=Preferences.Load();Assert(p.OpenAi&&p.OpenAiWidth==660&&p.OpenAiHeight==280&&!p.OpenAiAutoHeight&&p.OpenAiX==25&&p.OpenAiY==46&&!p.Gpt&&!p.Deep);
                });
                check("Appearance, resized geometry and auto-height mode persist",()=>{
                    var p=new Preferences {Appearance="dark",GptWidth=660,GptHeight=260,GptAutoHeight=false,DeepWidth=300,DeepAutoHeight=true};p.Save();var restored=Preferences.Load();
                    Assert(restored.Appearance=="dark"&&restored.GptWidth==660&&restored.GptHeight==260&&!restored.GptAutoHeight&&restored.DeepWidth==300&&restored.DeepAutoHeight);
                });
                check("Invalid appearance and dimensions recover to usable defaults",()=>{
                    File.WriteAllText(Paths.Preferences,"{\"Appearance\":\"bad\",\"GptWidth\":0,\"GptHeight\":-1,\"DeepWidth\":99999}");
                    var p=Preferences.Load();Assert(p.Appearance=="system"&&p.GptWidth==368&&p.GptHeight==500&&p.DeepWidth==1600);
                });
                check("Timed-out reset reuses persisted ID after restart and clears on success",()=>{
                    var p=new Preferences();string firstKey=null;
                    try {new ResetRedemption(p,key=>{firstKey=key;var source=new TaskCompletionSource<ResetResult>();source.SetException(new TimeoutException());return source.Task;}).Redeem().GetAwaiter().GetResult();}catch(TimeoutException){}
                    var restored=Preferences.Load();Assert(firstKey!=null&&restored.PendingResetKey==firstKey);
                    string secondKey=null;var result=new ResetRedemption(restored,key=>{secondKey=key;return Task.FromResult(ResetResult.Parse(Json.Read("{\"outcome\":\"alreadyRedeemed\"}")));}).Redeem().GetAwaiter().GetResult();
                    Assert(result.Success&&secondKey==firstKey&&Preferences.Load().PendingResetKey==null);
                });
                check("No-credit and ineligible results clear pending reset without success",()=>{
                    foreach(var outcome in new[]{"noCredit","nothingToReset"}) {
                        var p=new Preferences();var result=new ResetRedemption(p,key=>Task.FromResult(ResetResult.Parse(Json.Read("{\"outcome\":\""+outcome+"\"}")))).Redeem().GetAwaiter().GetResult();
                        Assert(!result.Success&&p.PendingResetKey==null&&Preferences.Load().PendingResetKey==null);
                    }
                });
                check("Corrupt settings fall back without breaking launch",()=>{
                    File.WriteAllText(Paths.Preferences,"not json");Assert(Preferences.Load().Interval==30);
                });
                check("Production storage uses Windows current-user LocalApplicationData",()=>{
                    var data=Paths.TestDataDirectory;
                    try {Paths.TestDataDirectory=null;Assert(Paths.DefaultData==Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TokenMonitor"));}
                    finally {Paths.TestDataDirectory=data;}
                });
                check("Fresh installation automatically creates user data without an install data folder",()=>StorageCase(temp,"fresh",()=>{
                    LocalStorage.Initialize();new Preferences {Appearance="dark"}.Save();SecretStore.Save("sk-test-only-fresh-install");
                    Assert(Preferences.Load().Appearance=="dark"&&SecretStore.Read()=="sk-test-only-fresh-install");
                    Assert(Directory.GetFileSystemEntries(Paths.Root).Length==0);
                }));
                check("Old settings, encrypted key and pending reset migrate without deleting originals",()=>StorageCase(temp,"migration",()=>{
                    string target=Paths.TestDataDirectory,legacy=Path.Combine(Paths.Root,"data"),pending=Guid.NewGuid().ToString();
                    Paths.TestDataDirectory=legacy;new Preferences {Appearance="dark",Gpt=false,GptWidth=660,PendingResetKey=pending}.Save();SecretStore.Save("sk-test-only-legacy-key");
                    byte[] oldKey=File.ReadAllBytes(Paths.Key),oldPrefs=File.ReadAllBytes(Paths.Preferences);
                    Paths.TestDataDirectory=target;Assert(LocalStorage.Migrate(legacy)==null);
                    var restored=Preferences.Load();Assert(restored.Appearance=="dark"&&!restored.Gpt&&restored.GptWidth==660&&restored.PendingResetKey==pending);
                    Assert(SecretStore.Read()=="sk-test-only-legacy-key"&&File.ReadAllBytes(Path.Combine(legacy,"deepseek.key")).SequenceEqual(oldKey)&&File.ReadAllBytes(Path.Combine(legacy,"settings.json")).SequenceEqual(oldPrefs));
                    Assert(LocalStorage.Migrate(legacy)==null&&File.ReadAllBytes(Paths.Key).SequenceEqual(oldKey));
                }));
                check("Existing user preferences win while missing legacy key is imported",()=>StorageCase(temp,"partial",()=>{
                    string target=Paths.TestDataDirectory,legacy=Path.Combine(Paths.Root,"data");
                    Paths.TestDataDirectory=legacy;new Preferences {Appearance="dark"}.Save();SecretStore.Save("sk-test-only-legacy-key");
                    Paths.TestDataDirectory=target;new Preferences {Appearance="light"}.Save();LocalStorage.Migrate(legacy);
                    Assert(Preferences.Load().Appearance=="light"&&SecretStore.Read()=="sk-test-only-legacy-key");
                    SecretStore.Save("sk-test-only-new-key");LocalStorage.Migrate(legacy);Assert(SecretStore.Read()=="sk-test-only-new-key");
                }));
                check("Undecryptable old key is preserved and produces actionable notice",()=>StorageCase(temp,"bad-key",()=>{
                    string legacy=Path.Combine(Paths.Root,"data");Directory.CreateDirectory(legacy);File.WriteAllBytes(Path.Combine(legacy,"deepseek.key"),new byte[]{1,2,3});
                    string notice=LocalStorage.Migrate(legacy);Assert(notice.Contains("重新输入")&&!File.Exists(Paths.Key)&&File.Exists(Path.Combine(legacy,"deepseek.key")));
                }));
                check("Malformed old preferences are not silently imported",()=>StorageCase(temp,"bad-prefs",()=>{
                    string legacy=Path.Combine(Paths.Root,"data");Directory.CreateDirectory(legacy);File.WriteAllText(Path.Combine(legacy,"settings.json"),"not json");
                    string notice=LocalStorage.Migrate(legacy);Assert(notice.Contains("格式无效")&&!File.Exists(Paths.Preferences));
                }));
                check("Saving works when Windows ACL denies writes to the program folder",()=>StorageCase(temp,"read-only-program",()=>{
                    var directory=new DirectoryInfo(Paths.Root);var original=directory.GetAccessControl();var denied=directory.GetAccessControl();
                    denied.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,FileSystemRights.Write,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Deny));
                    try {
                        directory.SetAccessControl(denied);bool blocked=false;
                        try {File.WriteAllText(Path.Combine(Paths.Root,"write-probe.txt"),"test");}catch(UnauthorizedAccessException){blocked=true;}
                        Assert(blocked);LocalStorage.Initialize();new Preferences {Appearance="dark"}.Save();SecretStore.Save("sk-test-only-readonly-program");
                        Assert(Preferences.Load().Appearance=="dark"&&SecretStore.Read()=="sk-test-only-readonly-program");
                        new Preferences {Appearance="light"}.Save();Assert(Preferences.Load().Appearance=="light");
                    } finally {directory.SetAccessControl(original);}
                }));
                check("Atomic write failure preserves previous file and cleans temporary ciphertext",()=>StorageCase(temp,"atomic-failure",()=>{
                    LocalStorage.Initialize();SecretStore.Save("sk-test-only-existing-key");byte[] previous=File.ReadAllBytes(Paths.Key);
                    File.SetAttributes(Paths.Key,FileAttributes.ReadOnly);bool failedWrite=false;
                    try {SecretStore.Save("sk-test-only-replacement-key");}catch(UnauthorizedAccessException){failedWrite=true;}
                    finally {File.SetAttributes(Paths.Key,FileAttributes.Normal);}
                    Assert(failedWrite&&File.ReadAllBytes(Paths.Key).SequenceEqual(previous)&&Directory.GetFiles(Paths.Data,"*.tmp").Length==0);
                }));
                check("Storage diagnostics distinguish permission, encryption and IO without raw secrets",()=>{
                    const string sensitive="sk-do-not-include-this-in-diagnostics";
                    Assert(LocalStorage.Explain(new UnauthorizedAccessException(sensitive),"保存设置").Contains("访问被拒绝"));
                    Assert(LocalStorage.Explain(new System.Security.Cryptography.CryptographicException(sensitive),"保存密钥").Contains("加密失败"));
                    var message=LocalStorage.Explain(new IOException(sensitive),"保存设置");Assert(message.Contains("磁盘空间")&&!message.Contains(sensitive)&&message.Contains("0x"));
                });
                check("Custom data location preserves key, preferences and pending reset, retaining source backup",()=>StorageCase(temp,"custom-location",()=>{
                    LocalStorage.Initialize();string original=Paths.Data,pending=Guid.NewGuid().ToString();
                    var prefs=new Preferences {Appearance="dark",GptWidth=660,PendingResetKey=pending};prefs.Save();SecretStore.Save("sk-test-only-custom-location");
                    byte[] originalKey=File.ReadAllBytes(Paths.Key);string destination=Path.Combine(temp,"custom-data 中文"),remembered=null;
                    StorageLocation.Relocate(destination,prefs,path=>remembered=path);
                    Assert(Paths.Data==destination&&remembered==destination&&SecretStore.Read()=="sk-test-only-custom-location");
                    Assert(Preferences.Load().PendingResetKey==pending&&Preferences.Load().GptWidth==660);
                    Assert(File.ReadAllBytes(Path.Combine(original,"deepseek.key")).SequenceEqual(originalKey)&&File.Exists(Path.Combine(original,"settings.json")));
                    new Preferences {Appearance="light"}.Save();Assert(Preferences.Load().Appearance=="light");
                }));
                check("Custom location supports first use without a saved key",()=>StorageCase(temp,"empty-location",()=>{
                    LocalStorage.Initialize();string destination=Path.Combine(temp,"empty-custom");
                    StorageLocation.Relocate(destination,new Preferences {Deep=false},path=>{});
                    Assert(Paths.Data==destination&&!File.Exists(Paths.Key)&&!Preferences.Load().Deep);
                }));
                check("OpenAI encrypted credentials relocate with settings and source backup retained",()=>StorageCase(temp,"openai-location",()=>{
                    LocalStorage.Initialize();var prefs=new Preferences {OpenAi=true};prefs.Save();
                    var connection=new OpenAiConnection {ApiKey="sk-test-only-openai-relocate",AdminKey="sk-admin-test-only-openai-relocate",ApiKeyId="key_relocate"};
                    OpenAiSecretStore.Save(connection);string source=Paths.Data;byte[] encrypted=File.ReadAllBytes(Paths.OpenAiKey);
                    StorageLocation.Relocate(Path.Combine(temp,"openai-custom"),prefs,path=>{});
                    Assert(OpenAiSecretStore.Read().AdminKey==connection.AdminKey&&Preferences.Load().OpenAi&&encrypted.SequenceEqual(File.ReadAllBytes(Paths.OpenAiKey))&&encrypted.SequenceEqual(File.ReadAllBytes(Path.Combine(source,"openai.key"))));
                }));
                check("OpenAI encrypted credentials migrate only when target has no saved connection",()=>StorageCase(temp,"openai-migration",()=>{
                    string target=Paths.Data,legacy=Path.Combine(Paths.Root,"data");Paths.TestDataDirectory=legacy;
                    OpenAiSecretStore.Save(new OpenAiConnection {ApiKey="sk-test-only-openai-legacy"});Paths.TestDataDirectory=target;
                    Assert(LocalStorage.Migrate(legacy)==null&&OpenAiSecretStore.Read().ApiKey=="sk-test-only-openai-legacy");
                    OpenAiSecretStore.Save(new OpenAiConnection {ApiKey="sk-test-only-openai-current"});LocalStorage.Migrate(legacy);
                    Assert(OpenAiSecretStore.Read().ApiKey=="sk-test-only-openai-current"&&File.Exists(Path.Combine(legacy,"openai.key")));
                }));
                check("Nonempty data destination is rejected without overwriting either side",()=>StorageCase(temp,"occupied-location",()=>{
                    LocalStorage.Initialize();new Preferences().Save();string original=Paths.Data,destination=Path.Combine(temp,"occupied-custom");Directory.CreateDirectory(destination);
                    File.WriteAllText(Path.Combine(destination,"keep.txt"),"existing data");bool rejected=false,committed=false;
                    try {StorageLocation.Relocate(destination,new Preferences(),path=>committed=true);}catch(ArgumentException){rejected=true;}
                    Assert(rejected&&!committed&&Paths.Data==original&&File.ReadAllText(Path.Combine(destination,"keep.txt"))=="existing data");
                }));
                check("Location persistence failure leaves original directory active",()=>StorageCase(temp,"location-save-failure",()=>{
                    LocalStorage.Initialize();SecretStore.Save("sk-test-only-original-active");string original=Paths.Data,destination=Path.Combine(temp,"uncommitted-custom");bool operationFailed=false;
                    try {StorageLocation.Relocate(destination,new Preferences(),path=>{throw new UnauthorizedAccessException();});}catch(UnauthorizedAccessException){operationFailed=true;}
                    Assert(operationFailed&&Paths.Data==original&&SecretStore.Read()=="sk-test-only-original-active"&&File.Exists(Path.Combine(destination,"deepseek.key")));
                }));
                check("Unwritable data destination leaves original location and data intact",()=>StorageCase(temp,"denied-location",()=>{
                    LocalStorage.Initialize();SecretStore.Save("sk-test-only-denied-destination");string original=Paths.Data,destination=Path.Combine(temp,"denied-custom");Directory.CreateDirectory(destination);
                    var directory=new DirectoryInfo(destination);var acl=directory.GetAccessControl();var denied=directory.GetAccessControl();
                    denied.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,FileSystemRights.Write,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Deny));
                    try {directory.SetAccessControl(denied);bool operationFailed=false,committed=false;
                        try {StorageLocation.Relocate(destination,new Preferences(),path=>committed=true);}catch(UnauthorizedAccessException){operationFailed=true;}
                        Assert(operationFailed&&!committed&&Paths.Data==original&&SecretStore.Read()=="sk-test-only-denied-destination");
                    }finally {directory.SetAccessControl(acl);}
                }));
                check("Choosing current data directory is a no-op and relative paths are rejected",()=>StorageCase(temp,"same-location",()=>{
                    LocalStorage.Initialize();string original=Paths.Data;bool committed=false;
                    StorageLocation.Relocate(original+"\\",new Preferences(),path=>committed=true);Assert(!committed&&Paths.Data==original);
                    bool rejected=false;try {StorageLocation.Relocate("relative",new Preferences(),path=>committed=true);}catch(ArgumentException){rejected=true;}Assert(rejected&&!committed);
                }));
            } finally {Paths.Root=saved;Paths.TestDataDirectory=savedData;Directory.Delete(temp,true);}
            File.WriteAllText(report,Json.Write(new {passed=passed,failed=failed}));return failed.Count==0?0:1;
        }
        static void Assert(bool condition) {if(!condition)throw new Exception("Assertion failed");}
        static void StorageCase(string root,string name,Action action) {
            string savedRoot=Paths.Root,savedData=Paths.TestDataDirectory;
            try {Paths.Root=Path.Combine(root,name,"program");Paths.TestDataDirectory=Path.Combine(root,name,"user-data");Directory.CreateDirectory(Paths.Root);action();}
            finally {Paths.Root=savedRoot;Paths.TestDataDirectory=savedData;LocalStorage.Notice=null;}
        }
    }
}
