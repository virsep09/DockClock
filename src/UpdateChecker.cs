using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace DockClock
{
    internal sealed class UpdateInfo
    {
        internal Version Version;
        internal string Tag;
        internal string Title;
        internal string Notes;
        internal string PageUrl;
        internal string AssetUrl;
        internal string AssetApiUrl;
        internal string AssetName;
        internal long AssetSize;
        internal string AssetSha256;

        internal bool HasInstaller { get { return !string.IsNullOrEmpty(AssetUrl); } }
    }

    /// <summary>
    /// Reads the public GitHub Releases API and downloads the newest installer.
    /// No account, token or telemetry is involved: this is a plain read-only HTTPS GET.
    /// </summary>
    internal static class Updater
    {
        internal const string ReleasesPage = "https://github.com/" + AppInfo.Repo + "/releases";
        const string LatestApi = "https://api.github.com/repos/" + AppInfo.Repo + "/releases/latest";
        const string TagsApi = "https://api.github.com/repos/" + AppInfo.Repo + "/tags";
        const string InstallerPrefix = "DockClock-Setup-";
        const string AppIdKey = "{5C3E9A17-7B4D-4A62-9F31-8E2C5D7A1B04}_is1";

        static Updater()
        {
            try
            {
                // TLS 1.2 is required by api.github.com. 3072 keeps this compiling
                // against older reference assemblies while using the modern runtime.
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            }
            catch { }
        }

        internal static Version Current
        {
            get
            {
                Version parsed;
                return Version.TryParse(AppInfo.Version, out parsed) ? parsed : new Version(0, 0, 0);
            }
        }

        internal static UpdateInfo Check(out string error)
        {
            return Check(Current, out error);
        }

        /// <summary>Returns null when the running build is already current.</summary>
        internal static UpdateInfo Check(Version current, out string error)
        {
            error = null;
            try
            {
                GitHubRelease release = TryLatestRelease();
                if (release != null)
                {
                    Version latest = ParseTag(release.TagName);
                    if (latest == null)
                    {
                        error = "无法识别 GitHub 上的版本号：" + (release.TagName ?? "?");
                        return null;
                    }
                    if (current != null && latest <= current) return null;

                    UpdateInfo info = new UpdateInfo();
                    info.Version = latest;
                    info.Tag = "V" + latest.ToString(3);
                    info.Title = string.IsNullOrEmpty(release.Name) ? info.Tag : release.Name.Trim();
                    info.Notes = release.Body ?? "";
                    info.PageUrl = Trusted(release.HtmlUrl) ? release.HtmlUrl : ReleasesPage;
                    GitHubAsset asset = SelectInstaller(release.Assets);
                    if (asset != null)
                    {
                        info.AssetUrl = asset.DownloadUrl;
                        info.AssetApiUrl = asset.ApiUrl;
                        info.AssetName = asset.Name;
                        info.AssetSize = asset.Size;
                        info.AssetSha256 = ParseDigest(asset.Digest);
                    }
                    return info;
                }

                // No release has been published yet. A tag alone is still enough to
                // tell the user that a newer build exists; they just have to open the page.
                GitHubTag[] tags = GetTags();
                Version newest = null;
                string newestTag = null;
                if (tags != null)
                {
                    foreach (GitHubTag tag in tags)
                    {
                        if (tag == null || string.IsNullOrEmpty(tag.Name)) continue;
                        if (tag.Name.IndexOf('-') >= 0) continue; // skip pre-release tags
                        Version parsed = ParseTag(tag.Name);
                        if (parsed != null && (newest == null || parsed > newest))
                        {
                            newest = parsed;
                            newestTag = tag.Name;
                        }
                    }
                }
                if (newest == null || (current != null && newest <= current)) return null;
                return new UpdateInfo
                {
                    Version = newest,
                    Tag = "V" + newest.ToString(3),
                    Title = newestTag,
                    Notes = "",
                    PageUrl = ReleasesPage
                };
            }
            catch (WebException ex)
            {
                error = Describe(ex);
                return null;
            }
            catch (Exception ex)
            {
                error = "检查更新失败：" + ex.Message;
                return null;
            }
        }

        /// <summary>Downloads <paramref name="info"/> to an exact local path, verifying size and digest.</summary>
        internal static void Download(UpdateInfo info, string destination, Action<int> progress, CancellationToken token)
        {
            if (info == null || !info.HasInstaller) throw new InvalidOperationException("没有可下载的安装包。");
            string part = destination + ".part";
            string directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            try
            {
                // api.github.com/releases/assets/<id> redirects to the same CDN as the
                // browser link. It is tried first because github.com itself is blocked
                // on some networks while the API host still works.
                Exception failure = null;
                bool attempted = false;
                string[] sources = { info.AssetApiUrl, info.AssetUrl };
                foreach (string source in sources)
                {
                    if (!Trusted(source)) continue;
                    attempted = true;
                    try
                    {
                        DownloadFrom(source, source == info.AssetApiUrl, part, info, progress, token);
                        failure = null;
                        break;
                    }
                    catch (OperationCanceledException)
                    {
                        TryDelete(part);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        if (token.IsCancellationRequested)
                        {
                            TryDelete(part);
                            throw new OperationCanceledException(token);
                        }
                        failure = ex;
                        TryDelete(part);
                    }
                }
                if (!attempted) throw new InvalidOperationException("安装包下载地址无效。");
                if (failure != null) throw failure;

                token.ThrowIfCancellationRequested();
                long length = new FileInfo(part).Length;
                if (info.AssetSize > 0 && length != info.AssetSize)
                    throw new InvalidDataException("安装包大小与发布信息不一致（" + length + " / " + info.AssetSize + " 字节）。");
                if (!string.IsNullOrEmpty(info.AssetSha256) && !VerifySha256(part, info.AssetSha256))
                    throw new InvalidDataException("安装包校验失败：SHA-256 与 GitHub 发布信息不匹配。");

                if (File.Exists(destination)) File.Delete(destination);
                File.Move(part, destination);
                if (progress != null) progress(100);
            }
            catch
            {
                TryDelete(part);
                throw;
            }
        }

        static void DownloadFrom(string url, bool apiAsset, string part, UpdateInfo info,
            Action<int> progress, CancellationToken token)
        {
            // Release downloads can crawl on slow networks: give the redirect and
            // each read a generous window instead of failing after 30 seconds.
            HttpWebRequest request = CreateRequest(url, 90000);
            if (apiAsset) request.Accept = "application/octet-stream";
            using (token.Register(delegate { try { request.Abort(); } catch { } }))
            using (WebResponse response = request.GetResponse())
            using (Stream input = response.GetResponseStream())
            using (FileStream output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                if (input == null) throw new IOException("GitHub 返回了空响应。");
                long total = response.ContentLength > 0 ? response.ContentLength : info.AssetSize;
                byte[] buffer = new byte[81920];
                long received = 0;
                int lastPercent = -1;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, read);
                    received += read;
                    if (total > 0 && progress != null)
                    {
                        int percent = (int)Math.Min(100, received * 100 / total);
                        if (percent != lastPercent && percent < 100)
                        {
                            lastPercent = percent;
                            progress(percent);
                        }
                    }
                }
                output.Flush();
            }
        }

        internal static bool OpenPage(string url)
        {
            string target = Trusted(url) ? url : ReleasesPage;
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Starts a hidden PowerShell helper that waits for this process to exit and
        /// only then launches the installer. Inno's mutex check would refuse an update
        /// while the old executable is still running.
        /// </summary>
        internal static bool LaunchInstallerAfterExit(string installer, int processId)
        {
            try
            {
                string script = "Wait-Process -Id " + processId +
                    " -ErrorAction SilentlyContinue; Start-Process -FilePath '" +
                    installer.Replace("'", "''") + "'";
                ProcessStartInfo start = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"" + script + "\"");
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                Process.Start(start);
                return true;
            }
            catch { return false; }
        }

        internal static bool IsInstalledCopy(string executable)
        {
            string directory;
            try { directory = Path.GetDirectoryName(Path.GetFullPath(executable)); }
            catch { return false; }

            string expected = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\DockClock");
            if (SamePath(directory, expected)) return true;

            string[] roots = { @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall",
                               @"HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\Uninstall",
                               @"HKEY_LOCAL_MACHINE\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
            foreach (string root in roots)
            {
                try
                {
                    object location = Registry.GetValue(root + "\\" + AppIdKey, "InstallLocation", null);
                    if (location is string && SamePath(directory, (string)location)) return true;
                }
                catch { }
            }
            return false;
        }

        internal static Version ParseTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            string text = tag.Trim();
            if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = text.Substring(1);
            int cut = text.IndexOfAny(new[] { '-', '+' });
            if (cut >= 0) text = text.Substring(0, cut);
            if (text.Length == 0) return null;

            string[] parts = text.Split('.');
            int[] numbers = new int[3];
            for (int i = 0; i < 3 && i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], out numbers[i]) || numbers[i] < 0) return null;
            }
            return new Version(numbers[0], numbers[1], numbers[2]);
        }

        static GitHubRelease TryLatestRelease()
        {
            try { return GetJson<GitHubRelease>(LatestApi); }
            catch (WebException ex)
            {
                HttpWebResponse response = ex.Response as HttpWebResponse;
                if (response != null && response.StatusCode == HttpStatusCode.NotFound) return null;
                throw;
            }
        }

        static GitHubTag[] GetTags()
        {
            try { return GetJson<GitHubTag[]>(TagsApi); }
            catch (WebException ex)
            {
                HttpWebResponse response = ex.Response as HttpWebResponse;
                if (response != null && response.StatusCode == HttpStatusCode.NotFound) return null;
                throw;
            }
        }

        static T GetJson<T>(string url) where T : class
        {
            HttpWebRequest request = CreateRequest(url, 30000);
            request.Accept = "application/vnd.github+json";
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (WebResponse response = request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            {
                if (stream == null) throw new IOException("GitHub 返回了空响应。");
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
                return serializer.ReadObject(stream) as T;
            }
        }

        static HttpWebRequest CreateRequest(string url, int timeout)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = AppInfo.UserAgent;
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;
            request.AllowAutoRedirect = true;
            request.KeepAlive = false;
            return request;
        }

        static GitHubAsset SelectInstaller(GitHubAsset[] assets)
        {
            if (assets == null) return null;
            GitHubAsset candidate = null;
            foreach (GitHubAsset asset in assets)
            {
                if (asset == null || string.IsNullOrEmpty(asset.Name)) continue;
                if (!asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (!Trusted(asset.DownloadUrl)) continue;
                bool installer = asset.Name.StartsWith(InstallerPrefix, StringComparison.OrdinalIgnoreCase);
                if (candidate == null || (installer && !candidate.Name.StartsWith(InstallerPrefix, StringComparison.OrdinalIgnoreCase)))
                    candidate = asset;
            }
            return candidate;
        }

        static string ParseDigest(string digest)
        {
            if (string.IsNullOrEmpty(digest)) return null;
            string value = digest.Trim();
            if (value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) value = value.Substring(7).Trim();
            if (value.Length != 64) return null;
            foreach (char c in value)
                if (!Uri.IsHexDigit(c)) return null;
            return value.ToLowerInvariant();
        }

        static bool VerifySha256(string path, string expected)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder text = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) text.Append(b.ToString("x2"));
                return string.Equals(text.ToString(), expected, StringComparison.OrdinalIgnoreCase);
            }
        }

        static bool Trusted(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
            if (uri.Scheme != Uri.UriSchemeHttps) return false;
            string host = uri.Host.ToLowerInvariant();
            return host == "github.com" || host.EndsWith(".github.com") ||
                   host == "objects.githubusercontent.com" || host.EndsWith(".githubusercontent.com");
        }

        static bool SamePath(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return false;
            return string.Equals(left.TrimEnd('\\'), right.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch { }
        }

        static string Describe(WebException ex)
        {
            HttpWebResponse response = ex.Response as HttpWebResponse;
            if (response != null)
            {
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return "GitHub 接口暂时拒绝访问（HTTP 403），可能请求过于频繁，请稍后再试。";
                if (response.StatusCode == HttpStatusCode.NotFound)
                    return "GitHub 上还没有发布版本。";
                return "GitHub 返回 HTTP " + (int)response.StatusCode + "。";
            }
            switch (ex.Status)
            {
                case WebExceptionStatus.Timeout:
                    return "连接 GitHub 超时，请检查网络或代理设置。";
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ProxyNameResolutionFailure:
                case WebExceptionStatus.ConnectFailure:
                    return "无法连接 GitHub，请检查网络或代理设置。";
                case WebExceptionStatus.TrustFailure:
                    return "无法验证 GitHub 的 HTTPS 证书。";
                case WebExceptionStatus.SecureChannelFailure:
                    return "无法建立到 GitHub 的安全连接（TLS）。";
                default:
                    return "网络请求失败：" + ex.Message;
            }
        }

        // DataContractJsonSerializer fills these fields directly.
#pragma warning disable 0649
        [DataContract]
        public sealed class GitHubRelease
        {
            [DataMember(Name = "tag_name")] public string TagName;
            [DataMember(Name = "name")] public string Name;
            [DataMember(Name = "body")] public string Body;
            [DataMember(Name = "html_url")] public string HtmlUrl;
            [DataMember(Name = "assets")] public GitHubAsset[] Assets;
        }

        [DataContract]
        public sealed class GitHubAsset
        {
            [DataMember(Name = "url")] public string ApiUrl;
            [DataMember(Name = "name")] public string Name;
            [DataMember(Name = "browser_download_url")] public string DownloadUrl;
            [DataMember(Name = "size")] public long Size;
            [DataMember(Name = "digest")] public string Digest;
        }

        [DataContract]
        public sealed class GitHubTag
        {
            [DataMember(Name = "name")] public string Name;
        }
#pragma warning restore 0649
    }
}
