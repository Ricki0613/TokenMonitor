using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace TokenMonitor {
    public static class OpenAiSecretStore {
        static readonly DpapiStore Store = new DpapiStore(()=>Paths.OpenAiKey, "TokenMonitor.OpenAI.v2");
        public static void Validate(OpenAiConnection connection) {
            if(connection==null)throw new ArgumentException("请输入有效的 OpenAI API Key。");
            try {
                OpenAiProvider.RequireSecret(connection.ApiKey,false);
                if(!string.IsNullOrEmpty(connection.AdminKey))OpenAiProvider.RequireSecret(connection.AdminKey,true);
                if(!string.IsNullOrEmpty(connection.ApiKeyId))OpenAiProvider.RequireKeyId(connection.ApiKeyId);
            } catch(ProviderException e) {throw new ArgumentException(e.Message);}
        }
        public static void Save(OpenAiConnection connection) {
            Validate(connection);
            Store.WriteText(Json.Write(connection));
        }
        public static OpenAiConnection Read() {
            if(!Store.Exists)throw new ProviderException("请在设置中使用 OpenAI API Key 登录。",300);
            return Decode(File.ReadAllBytes(Store.FilePath));
        }
        static OpenAiConnection Decode(byte[] encrypted) {
            var obj=Json.Read(Store.DecodeText(encrypted));
            var connection=new OpenAiConnection {ApiKey=Json.Str(obj,"ApiKey"),AdminKey=Json.Str(obj,"AdminKey"),ApiKeyId=Json.Str(obj,"ApiKeyId")};
            Validate(connection);return connection;
        }
        internal static void ValidateEncrypted(byte[] encrypted) {Decode(encrypted);}
    }
}
