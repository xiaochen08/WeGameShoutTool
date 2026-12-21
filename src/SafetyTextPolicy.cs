using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace WeGameShoutTool
{
    public sealed class SafetyFinding
    {
        public int LineNumber;
        public string Category;
    }

    internal sealed class SafetyRuleFile
    {
        public string Version { get; set; }
        public List<SafetyRuleCategory> Categories { get; set; }
    }

    internal sealed class SafetyRuleCategory
    {
        public string Name { get; set; }
        public List<string> FormsBase64 { get; set; }
    }

    public static class SafetyTextPolicy
    {
        /// <summary>
        /// 不可变 Aho-Corasick 自动机快照：零锁读取、严格 O(L) 单遍多模式扫描，零 GC 拷贝。
        /// </summary>
        private sealed class AutomatonNode
        {
            public readonly Dictionary<char, AutomatonNode> Next = new Dictionary<char, AutomatonNode>();
            public AutomatonNode Fail;
            public string OutputCategory; // first matching rule category with length >= 2
        }

        private sealed class CompiledSnapshot
        {
            public readonly AutomatonNode Root = new AutomatonNode();
            public readonly Dictionary<char, string> SingleCharExactRules = new Dictionary<char, string>();
        }

        private static readonly object SyncRoot = new object();
        private static volatile CompiledSnapshot activeSnapshot;

        static SafetyTextPolicy()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "safety-rules.v1.json");
            string resolved = StartupGuard.EnsureBundledDataFile(
                path,
                Path.Combine(StartupGuard.GetSafeLocalAppDataRoot(), "WeGameShoutTool"),
                "safety-rules.v1.json");
            if (File.Exists(resolved))
            {
                try
                {
                    LoadRules(resolved);
                }
                catch
                {
                    activeSnapshot = null;
                }
            }
        }

        public static bool RulesReady
        {
            get { return activeSnapshot != null; }
        }

        public static void LoadRules(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                throw new FileNotFoundException("安全规则文件不存在。", path);
            }

            string json = File.ReadAllText(path, Encoding.UTF8);
            SafetyRuleFile file = new JavaScriptSerializer().Deserialize<SafetyRuleFile>(json);
            if (file == null || file.Version != "1" || file.Categories == null || file.Categories.Count == 0)
            {
                throw new InvalidDataException("安全规则文件结构或版本不兼容。");
            }

            CompiledSnapshot snapshot = new CompiledSnapshot();
            foreach (SafetyRuleCategory category in file.Categories)
            {
                if (category == null || string.IsNullOrWhiteSpace(category.Name) || category.FormsBase64 == null)
                {
                    throw new InvalidDataException("安全规则类别无效。");
                }
                foreach (string encoded in category.FormsBase64)
                {
                    string decoded;
                    try
                    {
                        decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidDataException("安全规则包含无法解码的条目。", ex);
                    }
                    string normalized = NormalizeCore(decoded);
                    if (normalized.Length == 0)
                    {
                        throw new InvalidDataException("安全规则包含空条目。");
                    }
                    if (normalized.Length == 1)
                    {
                        if (!snapshot.SingleCharExactRules.ContainsKey(normalized[0]))
                        {
                            snapshot.SingleCharExactRules[normalized[0]] = category.Name;
                        }
                    }
                    else
                    {
                        AutomatonNode cur = snapshot.Root;
                        for (int i = 0; i < normalized.Length; i++)
                        {
                            char c = normalized[i];
                            AutomatonNode next;
                            if (!cur.Next.TryGetValue(c, out next))
                            {
                                next = new AutomatonNode();
                                cur.Next[c] = next;
                            }
                            cur = next;
                        }
                        if (cur.OutputCategory == null)
                        {
                            cur.OutputCategory = category.Name;
                        }
                    }
                }
            }

            // Build Aho-Corasick failure links via BFS
            Queue<AutomatonNode> queue = new Queue<AutomatonNode>();
            foreach (KeyValuePair<char, AutomatonNode> kv in snapshot.Root.Next)
            {
                kv.Value.Fail = snapshot.Root;
                queue.Enqueue(kv.Value);
            }
            while (queue.Count > 0)
            {
                AutomatonNode current = queue.Dequeue();
                foreach (KeyValuePair<char, AutomatonNode> kv in current.Next)
                {
                    char ch = kv.Key;
                    AutomatonNode child = kv.Value;
                    AutomatonNode fallback = current.Fail;
                    while (fallback != null && !fallback.Next.ContainsKey(ch))
                    {
                        fallback = fallback.Fail;
                    }
                    child.Fail = fallback == null ? snapshot.Root : fallback.Next[ch];
                    if (child.OutputCategory == null && child.Fail != null)
                    {
                        child.OutputCategory = child.Fail.OutputCategory;
                    }
                    queue.Enqueue(child);
                }
            }

            lock (SyncRoot)
            {
                activeSnapshot = snapshot;
            }
        }

        public static string NormalizeForTesting(string value)
        {
            return NormalizeCore(value);
        }

        public static string CheckTextForTesting(string value)
        {
            string body = RemoveAudiencePrefix(value ?? string.Empty);
            string normalized = NormalizeCore(body);
            if (normalized.Length == 0)
            {
                return null;
            }

            CompiledSnapshot snapshot = activeSnapshot;
            if (snapshot == null)
            {
                return "安全规则不可用";
            }

            // Exact single-character rule check (preserves original contract)
            if (normalized.Length == 1)
            {
                string singleCat;
                if (snapshot.SingleCharExactRules.TryGetValue(normalized[0], out singleCat))
                {
                    return singleCat;
                }
                return null;
            }

            // Linear O(L) Aho-Corasick scan
            AutomatonNode node = snapshot.Root;
            for (int i = 0; i < normalized.Length; i++)
            {
                char ch = normalized[i];
                AutomatonNode next;
                while (node != snapshot.Root && !node.Next.TryGetValue(ch, out next))
                {
                    node = node.Fail;
                }
                if (node.Next.TryGetValue(ch, out next))
                {
                    node = next;
                }
                if (node.OutputCategory != null)
                {
                    return node.OutputCategory;
                }
            }
            return null;
        }

        public static SafetyFinding CheckAllForTesting(string[] phrases)
        {
            if (phrases == null)
            {
                return new SafetyFinding { LineNumber = 0, Category = "内容不存在" };
            }
            for (int i = 0; i < phrases.Length; i++)
            {
                string category = CheckTextForTesting(phrases[i]);
                if (category != null)
                {
                    return new SafetyFinding { LineNumber = i + 1, Category = category };
                }
            }
            return null;
        }

        private static string NormalizeCore(string value)
        {
            string folded = (value ?? string.Empty).Normalize(NormalizationForm.FormKC).ToLowerInvariant();
            StringBuilder builder = new StringBuilder(folded.Length);
            foreach (char raw in folded)
            {
                char c = FoldSubstitution(raw);
                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
                if (char.IsWhiteSpace(c)
                    || char.IsControl(c)
                    || category == UnicodeCategory.Format
                    || category == UnicodeCategory.Control
                    || category == UnicodeCategory.ConnectorPunctuation
                    || category == UnicodeCategory.DashPunctuation
                    || category == UnicodeCategory.OpenPunctuation
                    || category == UnicodeCategory.ClosePunctuation
                    || category == UnicodeCategory.InitialQuotePunctuation
                    || category == UnicodeCategory.FinalQuotePunctuation
                    || category == UnicodeCategory.OtherPunctuation
                    || category == UnicodeCategory.MathSymbol
                    || category == UnicodeCategory.CurrencySymbol
                    || category == UnicodeCategory.ModifierSymbol
                    || category == UnicodeCategory.OtherSymbol)
                {
                    continue;
                }
                builder.Append(c);
            }
            return builder.ToString();
        }

        private static char FoldSubstitution(char c)
        {
            switch (c)
            {
                case '0': return 'o';
                case '1': return 'i';
                case '3': return 'e';
                case '4': return 'a';
                case '5': return 's';
                case '7': return 't';
                case '8': return 'b';
                case '9': return 'g';
                default: return c;
            }
        }

        private static string RemoveAudiencePrefix(string value)
        {
            string trimmed = value.Trim();
            if (trimmed.StartsWith("/all", StringComparison.OrdinalIgnoreCase)
                && trimmed.Length > 4
                && char.IsWhiteSpace(trimmed[4]))
            {
                return trimmed.Substring(5).TrimStart();
            }
            return trimmed;
        }
    }
}
