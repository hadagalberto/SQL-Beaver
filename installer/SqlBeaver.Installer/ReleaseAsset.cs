using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace SqlBeaver.Installer
{
    internal static class ReleaseAsset
    {
        internal static Uri FindVsix(string json, string repository)
        {
            var serializer = new DataContractJsonSerializer(typeof(Release));
            using (var content = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var release = (Release)serializer.ReadObject(content);
                if (release?.Assets == null)
                    return null;

                string prefix = "/" + repository + "/releases/download/";
                foreach (Asset asset in release.Assets)
                {
                    if (!Uri.TryCreate(asset?.DownloadUrl, UriKind.Absolute, out Uri url) ||
                        url.Scheme != Uri.UriSchemeHttps || url.Host != "github.com" || !url.IsDefaultPort ||
                        url.UserInfo.Length != 0 || !url.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string name = Path.GetFileName(url.AbsolutePath);
                    if (name.StartsWith("SqlBeaver-", StringComparison.OrdinalIgnoreCase) &&
                        name.EndsWith(".vsix", StringComparison.OrdinalIgnoreCase))
                        return url;
                }
                return null;
            }
        }

        [DataContract]
        private sealed class Release
        {
            [DataMember(Name = "assets")]
            public Asset[] Assets { get; set; }
        }

        [DataContract]
        private sealed class Asset
        {
            [DataMember(Name = "browser_download_url")]
            public string DownloadUrl { get; set; }
        }
    }
}
