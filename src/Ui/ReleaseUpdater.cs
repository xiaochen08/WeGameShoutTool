using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WeGameShoutTool.Ui
{
    public sealed class ReleaseUpdateInfo
    {
        public bool HasUpdate { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string TagName { get; set; }
        public string Title { get; set; }
        public string Notes { get; set; }
        public string HtmlUrl { get; set; }
        public string DownloadUrl { get; set; }
        public string AssetName { get; set; }
        public long AssetSize { get; set; }
        public string Error { get; set; }
    }

    /// <summary>
    /// GitHub Releases 更新检查与下载器：
    /// 指向 https://api.github.com/repos/xiaochen08/WeGameShoutTool/releases/latest
    /// 下载完成后启动新 EXE，由新版的 VersionAuthority + SingleInstanceGuard 自动关闭旧版并接管。
    /// </summary>
    public static class ReleaseUpdater
    {
        public const string RepoSlug = "xiaochen08/WeGameShoutTool";
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/" + RepoSlug + "/releases/latest";
        public const string ReleasesPageUrl = "https://github.com/" + RepoSlug + "/releases";

        public static Task<ReleaseUpdateInfo> CheckAsync()
        {
            return Task.Run(delegate
            {
                return CheckSync();
            });
        }

        public static ReleaseUpdateInfo CheckSync()
        {
            ReleaseUpdateInfo result = new ReleaseUpdateInfo
            {
                CurrentVersion = ToolCompatibility.ToolVersion,
                HtmlUrl = ReleasesPageUrl
            };

            try
            {
                EnsureTls12();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleaseApiUrl);
                req.Method = "GET";
                req.UserAgent = "WAGAMEShoutTool/" + ToolCompatibility.ToolVersion;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                string body;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    body = sr.ReadToEnd();
                }

                JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(body);
                if (root == null)
                {
                    result.Error = "返回数据为空。";
                    return result;
                }

                string tag = GetString(root, "tag_name");
                string normalizedTag = (tag ?? string.Empty).Trim().TrimStart('v', 'V');
                result.TagName = tag ?? string.Empty;
                result.LatestVersion = normalizedTag;
                result.Title = GetString(root, "name");
                result.Notes = TruncateNotes(GetString(root, "body"));
                string htmlUrl = GetString(root, "html_url");
                if (!string.IsNullOrWhiteSpace(htmlUrl)) result.HtmlUrl = htmlUrl;

                object assetsObj;
                if (root.TryGetValue("assets", out assetsObj) && assetsObj is System.Collections.ArrayList)
                {
                    System.Collections.ArrayList assets = (System.Collections.ArrayList)assetsObj;
                    Dictionary<string, object> bestExe = null;
                    foreach (object item in assets)
                    {
                        Dictionary<string, object> a = item as Dictionary<string, object>;
                        if (a == null) continue;
                        string name = GetString(a, "name") ?? string.Empty;
                        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            if (name.IndexOf("WAGAME", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                bestExe = a;
                                break;
                            }
                            if (bestExe == null) bestExe = a;
                        }
                    }
                    if (bestExe != null)
                    {
                        result.AssetName = GetString(bestExe, "name");
                        result.DownloadUrl = GetString(bestExe, "browser_download_url");
                        result.AssetSize = GetLong(bestExe, "size");
                    }
                }

                result.HasUpdate = !string.IsNullOrWhiteSpace(result.LatestVersion)
                    && VersionAuthority.CompareVersionStrings(result.LatestVersion, result.CurrentVersion) > 0;
                return result;
            }
            catch (WebException ex)
            {
                HttpWebResponse errResp = ex.Response as HttpWebResponse;
                if (errResp != null && errResp.StatusCode == HttpStatusCode.NotFound)
                {
                    result.Error = "仓库尚未发布任何 Release。";
                }
                else
                {
                    result.Error = "无法连接 GitHub（" + ex.Message + "）。";
                }
                return result;
            }
            catch (Exception ex)
            {
                result.Error = "检查更新失败：" + ex.Message;
                return result;
            }
        }

        public static Task<string> DownloadAndLaunchAsync(ReleaseUpdateInfo info, Action<int, string> onProgress)
        {
            return Task.Run(delegate
            {
                if (info == null || string.IsNullOrWhiteSpace(info.DownloadUrl))
                {
                    throw new InvalidOperationException("当前 Release 没有可直接下载的安装包，请前往 Release 页面手动下载。");
                }

                EnsureTls12();
                string dir = Path.Combine(Path.GetTempPath(), "WAGAME-Update");
                Directory.CreateDirectory(dir);
                string fileName = string.IsNullOrWhiteSpace(info.AssetName)
                    ? ("WAGAME喊话自定义工具-v" + info.LatestVersion + ".exe")
                    : info.AssetName;
                foreach (char bad in Path.GetInvalidFileNameChars())
                {
                    fileName = fileName.Replace(bad, '_');
                }
                string targetPath = Path.Combine(dir, fileName);
                string tmpPath = targetPath + ".download";

                if (onProgress != null) onProgress(5, "正在连接 GitHub 下载新版本…");

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(info.DownloadUrl);
                req.Method = "GET";
                req.UserAgent = "WAGAMEShoutTool/" + ToolCompatibility.ToolVersion;
                req.AllowAutoRedirect = true;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream input = resp.GetResponseStream())
                using (FileStream output = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    long total = resp.ContentLength > 0 ? resp.ContentLength : info.AssetSize;
                    byte[] buffer = new byte[64 * 1024];
                    long received = 0;
                    int lastPercent = -1;
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, read);
                        received += read;
                        if (total > 0 && onProgress != null)
                        {
                            int pct = (int)Math.Min(98, Math.Max(5, (received * 100L) / total));
                            if (pct != lastPercent)
                            {
                                lastPercent = pct;
                                onProgress(pct, "正在下载新版本 " + pct + "%…");
                            }
                        }
                    }
                }

                // Basic PE header verification ("MZ")
                byte[] header = new byte[2];
                using (FileStream check = File.OpenRead(tmpPath))
                {
                    if (check.Length < 102400 || check.Read(header, 0, 2) < 2 || header[0] != 0x4D || header[1] != 0x5A)
                    {
                        try { File.Delete(tmpPath); } catch { }
                        throw new InvalidDataException("下载文件校验失败，可能网络中断或被拦截。");
                    }
                }

                if (File.Exists(targetPath)) File.Delete(targetPath);
                File.Move(tmpPath, targetPath);

                if (onProgress != null) onProgress(100, "下载完成，正在启动新版本并自动接管…");

                Process.Start(new ProcessStartInfo
                {
                    FileName = targetPath,
                    WorkingDirectory = dir,
                    UseShellExecute = true
                });

                return targetPath;
            });
        }

        private static void EnsureTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            object v;
            if (dict != null && dict.TryGetValue(key, out v) && v != null)
            {
                return Convert.ToString(v);
            }
            return null;
        }

        private static long GetLong(Dictionary<string, object> dict, string key)
        {
            object v;
            if (dict != null && dict.TryGetValue(key, out v) && v != null)
            {
                long n;
                if (long.TryParse(Convert.ToString(v), out n)) return n;
            }
            return 0;
        }

        private static string TruncateNotes(string raw)
        {
            string s = (raw ?? string.Empty).Trim();
            if (s.Length > 1200) s = s.Substring(0, 1200) + "\n…";
            return s;
        }
    }
}
