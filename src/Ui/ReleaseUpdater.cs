using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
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
    /// GitHub Releases 更新检查与下载器（免疫 api.github.com 匿名 60次/小时 403 限流）：
    /// 1. 主通道：通过 https://github.com/.../releases/latest 的 302 Location 提取最新 tag（零 API 限流）。
    /// 2. 资产解析：通过 .../releases/expanded_assets/{tag} 提取最新 .exe 下载直链（零 API 限流）。
    /// 3. 更新日志：尽力从 api.github.com 拉取正文，若遇到 403 限流静默降级为简洁提示，不影响升级。
    /// 4. 兜底通道：若主通道异常，回退至 REST API 并提供友好的错误说明。
    /// </summary>
    public static class ReleaseUpdater
    {
        public const string RepoSlug = "xiaochen08/WeGameShoutTool";
        public const string LatestReleasePageUrl = "https://github.com/" + RepoSlug + "/releases/latest";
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

            EnsureTls12();

            // Primary channel: GitHub web redirect (NO REST API rate limit!)
            string webError = null;
            if (TryCheckViaWebRedirect(result, out webError))
            {
                return result;
            }

            // Fallback channel: REST API
            string apiError = null;
            if (TryCheckViaRestApi(result, out apiError))
            {
                return result;
            }

            result.Error = !string.IsNullOrWhiteSpace(apiError) ? apiError : (webError ?? "检查更新失败，请稍后重试。");
            return result;
        }

        private static bool TryCheckViaWebRedirect(ReleaseUpdateInfo result, out string error)
        {
            error = null;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleasePageUrl);
                req.Method = "GET";
                req.UserAgent = "WAGAMEShoutTool/" + ToolCompatibility.ToolVersion;
                req.AllowAutoRedirect = false;
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;

                string location = null;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if ((int)resp.StatusCode >= 300 && (int)resp.StatusCode < 400)
                    {
                        location = resp.Headers["Location"];
                    }
                    else if (resp.ResponseUri != null)
                    {
                        location = resp.ResponseUri.AbsoluteUri;
                    }
                }

                if (string.IsNullOrWhiteSpace(location))
                {
                    error = "未能获取最新版本跳转地址。";
                    return false;
                }

                int tagIdx = location.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
                if (tagIdx < 0)
                {
                    // Repo might have no releases yet
                    if (location.EndsWith("/releases", StringComparison.OrdinalIgnoreCase))
                    {
                        result.HasUpdate = false;
                        result.LatestVersion = result.CurrentVersion;
                        return true;
                    }
                    error = "未解析到最新版本标签。";
                    return false;
                }

                string tag = Uri.UnescapeDataString(location.Substring(tagIdx + "/releases/tag/".Length).Trim().TrimEnd('/'));
                int qIdx = tag.IndexOfAny(new char[] { '?', '#' });
                if (qIdx >= 0) tag = tag.Substring(0, qIdx);

                string latestVer = tag.TrimStart('v', 'V');
                result.TagName = tag;
                result.LatestVersion = latestVer;
                result.HtmlUrl = "https://github.com/" + RepoSlug + "/releases/tag/" + Uri.EscapeDataString(tag);
                result.Title = "WAGAME 喊话自定义工具 V" + latestVer;
                result.HasUpdate = !string.IsNullOrWhiteSpace(latestVer)
                    && VersionAuthority.CompareVersionStrings(latestVer, result.CurrentVersion) > 0;

                if (result.HasUpdate)
                {
                    TryResolveAssetViaExpandedAssets(tag, result);
                    TryEnrichNotesViaApi(tag, result);
                    if (string.IsNullOrWhiteSpace(result.Notes))
                    {
                        TryEnrichNotesViaWebPage(tag, result);
                    }
                    if (string.IsNullOrWhiteSpace(result.Notes))
                    {
                        result.Notes = "检测到新版本 V" + latestVer + "，点击「立即下载并更新」即可自动下载并无缝升级，升级完成后打开即可查看完整进化战报！";
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "无法连接 GitHub（" + ex.Message + "）。";
                return false;
            }
        }

        private static void TryResolveAssetViaExpandedAssets(string tag, ReleaseUpdateInfo result)
        {
            try
            {
                string url = "https://github.com/" + RepoSlug + "/releases/expanded_assets/" + Uri.EscapeDataString(tag);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = "WAGAMEShoutTool/" + ToolCompatibility.ToolVersion;
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                string html;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    html = sr.ReadToEnd();
                }

                string pattern = "href=\"(/" + Regex.Escape(RepoSlug) + "/releases/download/[^\"]+\\.exe)\"";
                MatchCollection matches = Regex.Matches(html, pattern, RegexOptions.IgnoreCase);
                string bestHref = null;
                foreach (Match m in matches)
                {
                    string href = m.Groups[1].Value;
                    if (href.IndexOf("WAGAME", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        bestHref = href;
                        break;
                    }
                    if (bestHref == null) bestHref = href;
                }
                if (!string.IsNullOrEmpty(bestHref))
                {
                    result.DownloadUrl = "https://github.com" + bestHref;
                    int slash = bestHref.LastIndexOf('/');
                    result.AssetName = slash >= 0 ? Uri.UnescapeDataString(bestHref.Substring(slash + 1)) : ("WAGAME-v" + result.LatestVersion + ".exe");
                }
            }
            catch
            {
                // Ignore; user can still click "前往 Release 页面"
            }
        }

        private static void TryEnrichNotesViaApi(string tag, ReleaseUpdateInfo result)
        {
            try
            {
                string url = "https://api.github.com/repos/" + RepoSlug + "/releases/tags/" + Uri.EscapeDataString(tag);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = "WAGAMEShoutTool/" + ToolCompatibility.ToolVersion;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 4500;
                req.ReadWriteTimeout = 4500;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 };
                    Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                    if (root != null)
                    {
                        string name = GetString(root, "name");
                        if (!string.IsNullOrWhiteSpace(name)) result.Title = name;
                        string notes = TruncateNotes(GetString(root, "body"));
                        if (!string.IsNullOrWhiteSpace(notes)) result.Notes = notes;
                    }
                }
            }
            catch
            {
                // Silently ignore API 403 rate limits when fetching optional notes
            }
        }

        private static void TryEnrichNotesViaWebPage(string tag, ReleaseUpdateInfo result)
        {
            try
            {
                string url = "https://github.com/" + RepoSlug + "/releases/tag/" + Uri.EscapeDataString(tag);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = "WAGAMEShoutTool/" + ToolCompatibility.ToolVersion;
                req.Timeout = 5500;
                req.ReadWriteTimeout = 5500;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                string html;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    html = sr.ReadToEnd();
                }

                Match m = Regex.Match(html, @"<div[^>]*class=""[^""]*markdown-body[^""]*""[^>]*>([\s\S]*?)</div>", RegexOptions.IgnoreCase);
                if (!m.Success) return;
                string raw = m.Groups[1].Value;
                raw = Regex.Replace(raw, @"<\s*(?:br|/p|/div|/h[1-6]|/li)\s*/?>", "\n", RegexOptions.IgnoreCase);
                raw = Regex.Replace(raw, @"<\s*li[^>]*>", "• ", RegexOptions.IgnoreCase);
                raw = Regex.Replace(raw, @"<[^>]+>", string.Empty);
                raw = WebUtility.HtmlDecode(raw);
                raw = Regex.Replace(raw, @"[ \t]+\n", "\n");
                raw = Regex.Replace(raw, @"\n{3,}", "\n\n").Trim();
                string cleaned = TruncateNotes(raw);
                if (!string.IsNullOrWhiteSpace(cleaned))
                {
                    result.Notes = cleaned;
                }
            }
            catch
            {
            }
        }

        private static bool TryCheckViaRestApi(ReleaseUpdateInfo result, out string error)
        {
            error = null;
            try
            {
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
                    error = "返回数据为空。";
                    return false;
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
                return true;
            }
            catch (WebException ex)
            {
                HttpWebResponse errResp = ex.Response as HttpWebResponse;
                if (errResp != null && errResp.StatusCode == HttpStatusCode.NotFound)
                {
                    error = "仓库尚未发布任何 Release。";
                }
                else if (errResp != null && errResp.StatusCode == HttpStatusCode.Forbidden && errResp.Headers["X-RateLimit-Remaining"] == "0")
                {
                    error = "当前网络请求 GitHub 过于频繁（API 限流），请稍后再试或直接打开 Release 页面下载。";
                }
                else
                {
                    error = "无法连接 GitHub（" + ex.Message + "）。";
                }
                return false;
            }
            catch (Exception ex)
            {
                error = "检查更新失败：" + ex.Message;
                return false;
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
                // Store downloaded updates in a persistent LocalAppData folder (NOT %TEMP%),
                // so registry authority & desktop shortcuts never turn into dead links after disk cleanup.
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WAGAME",
                    "app");
                Directory.CreateDirectory(dir);
                string fileName = string.IsNullOrWhiteSpace(info.AssetName)
                    ? ("WAGAME喊话自定义工具-v" + info.LatestVersion + ".exe")
                    : info.AssetName;
                foreach (char bad in Path.GetInvalidFileNameChars())
                {
                    fileName = fileName.Replace(bad, '_');
                }
                string targetPath = Path.Combine(dir, fileName);
                string tmpPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".download";

                if (onProgress != null) onProgress(5, "正在连接 GitHub 下载新版本…");

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(info.DownloadUrl);
                req.Method = "GET";
                req.UserAgent = "WAGAMEShoutTool/" + ToolCompatibility.ToolVersion;
                req.AllowAutoRedirect = true;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;

                try
                {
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
                        output.Flush(true);
                    }

                    // Basic PE header verification ("MZ")
                    byte[] header = new byte[2];
                    using (FileStream check = File.OpenRead(tmpPath))
                    {
                        if (check.Length < 102400 || check.Read(header, 0, 2) < 2 || header[0] != 0x4D || header[1] != 0x5A)
                        {
                            throw new InvalidDataException("下载文件校验失败，可能网络中断或被拦截。");
                        }
                    }

                    if (File.Exists(targetPath))
                    {
                        try
                        {
                            File.Replace(tmpPath, targetPath, null, true);
                        }
                        catch
                        {
                            File.Delete(targetPath);
                            File.Move(tmpPath, targetPath);
                        }
                    }
                    else
                    {
                        File.Move(tmpPath, targetPath);
                    }
                }
                finally
                {
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                }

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
