using System;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;
namespace TokenMonitor {
internal sealed class KimiBalance {
 public double? Amount,Cash,Voucher;
 public string Status;
 public KimiBalance(string status){Status=status;}
 public KimiBalance(double amount){Amount=amount;Status="已同步 "+UI.Clock(DateTimeOffset.UtcNow);}
}
internal static class Kimi {
 static readonly DpapiStore Store=new DpapiStore(()=>Path.Combine(Paths.Data,"kimi.key"),null);
 static readonly HttpClient Http=CreateHttpClient();
 static IntPtr cachedWindowHandle=IntPtr.Zero;
 static readonly object probeLock=new object();
 static Task<QuotaWindow> activeProbe;

 static HttpClient CreateHttpClient() {
     ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
     var client=new HttpClient(new HttpClientHandler {AllowAutoRedirect=false}) {Timeout=TimeSpan.FromSeconds(12)};
     client.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.UserAgent);
     return client;
 }

 public static async Task<KimiBalance> Balance(string input,bool save){
     try{
         string key=input;
         if(!save){
             if(!Store.Exists)return new KimiBalance("尚未连接 Kimi API");
             key=Store.ReadText();
         }
         if(string.IsNullOrWhiteSpace(key)||!key.Trim().StartsWith("sk-"))
             return new KimiBalance("请输入有效的 Kimi API Key");
         string trimmed=key.Trim();
         using(var request=new HttpRequestMessage(HttpMethod.Get,"https://api.moonshot.cn/v1/users/me/balance")){
             request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",trimmed);
             using(var r=await Http.SendAsync(request).ConfigureAwait(false)){
                 int code=(int)r.StatusCode;
                 if(code==401||code==403)return new KimiBalance("Kimi API 密钥无效或无权访问，请在设置中更新");
                 if(code==429)return new KimiBalance("Kimi 查询频率受限，稍后自动重试");
                 if(!r.IsSuccessStatusCode)return new KimiBalance("余额查询失败（HTTP "+code+"）");
                 var data=Json.Child(Json.Read(await r.Content.ReadAsStringAsync().ConfigureAwait(false)),"data");
                 var balance=Json.Number(data,"available_balance");
                 if(!balance.HasValue)return new KimiBalance("未返回可用余额");
                 if(save)Store.WriteText(trimmed);
                 return new KimiBalance(balance.Value){Cash=Json.Number(data,"cash_balance"),Voucher=Json.Number(data,"voucher_balance")};
             }
         }
     }catch(TaskCanceledException){
         return new KimiBalance("Kimi 余额查询超时，稍后自动重试");
     }catch(HttpRequestException){
         return new KimiBalance("Kimi 网络连接失败，请检查网络或代理设置");
     }catch(CryptographicException){
         return new KimiBalance("无法解密 Kimi 密钥，请在设置中重新保存");
     }catch(Exception){
         return new KimiBalance("余额查询或保存失败，请检查网络和连接设置");
     }
 }

 internal static QuotaWindow ParseUsage(string text) {
     if(!text.Contains("用量进度")&&!text.Contains("我的订阅"))return null;
     var match=Regex.Match(text,@"总使用量\s*[:：]?\s*(\d+(?:\.\d+)?)\s*%");
     double used;
     if(!match.Success||!double.TryParse(match.Groups[1].Value,NumberStyles.Number,CultureInfo.InvariantCulture,out used)||used>100)return null;
     var window=new QuotaWindow {Label="订阅剩余额度",Used=used};
     var reset=Regex.Match(text,@"(\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2})\s*后重置");
     DateTime local;
     if(reset.Success&&DateTime.TryParseExact(reset.Groups[1].Value,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out local))
         window.Reset=new DateTimeOffset(local);
     return window;
 }

 static QuotaWindow TryReadWindow(IntPtr handle) {
     if(handle==IntPtr.Zero)return null;
     try {
         var root=AutomationElement.FromHandle(handle);
         if(root==null)return null;
         var condition=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text);
         var labels=root.FindAll(TreeScope.Descendants,condition).Cast<AutomationElement>().Select(node=>node.Current.Name);
         return ParseUsage(string.Join(" ",labels));
     } catch(InvalidOperationException){} catch(ElementNotAvailableException){} catch(System.Runtime.InteropServices.COMException){} catch(System.ComponentModel.Win32Exception){}
     return null;
 }

 public static async Task<QuotaWindow> Usage() {
     Task<QuotaWindow> probe;
     lock(probeLock){
     if(activeProbe==null||activeProbe.IsCompleted)activeProbe=Task.Run(()=>{
         if(cachedWindowHandle!=IntPtr.Zero){
             var cached=TryReadWindow(cachedWindowHandle);
             if(cached!=null)return cached;
             cachedWindowHandle=IntPtr.Zero;
         }
         foreach(var process in Process.GetProcessesByName("Kimi"))using(process){
             try {
                 var handle=process.MainWindowHandle;
                 if(handle==IntPtr.Zero)continue;
                 var reading=TryReadWindow(handle);
                 if(reading!=null){cachedWindowHandle=handle;return reading;}
             } catch(InvalidOperationException){} catch(System.ComponentModel.Win32Exception){}
         }
         return (QuotaWindow)null;
     });
     probe=activeProbe;
     }
     if(await Task.WhenAny(probe,Task.Delay(4000)).ConfigureAwait(false)!=probe)return null;
     return await probe.ConfigureAwait(false);
 }
}}
