using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

namespace WeGameShoutTool
{
    internal sealed class IdiomItem
    {
        public int id { get; set; }
        public int c { get; set; }
        public string i { get; set; }
        public string p { get; set; }
        public string d { get; set; }
        public string s { get; set; }
    }

    internal sealed class IdiomPackFile
    {
        public int v { get; set; }
        public string[] cats { get; set; }
        public List<IdiomItem> items { get; set; }
    }

    /// <summary>
    /// Embedded-only, non-exportable ARAM idiom dictionary library.
    /// Intentionally provides NO export or disk-write APIs.
    /// </summary>
    internal sealed class IdiomLibrary
    {
        private const string ResourceName = "WeGameShoutTool.data.idioms.bin";
        private static readonly byte[] MaskKey = Encoding.UTF8.GetBytes("WeGameShoutTool-IdiomVault-v1-NoExport-2026");

        private readonly string[] categories;
        private readonly List<IdiomItem> items;
        private readonly Dictionary<int, IdiomItem> itemsById;
        private readonly HashSet<string> protectedSendTexts;

        private IdiomLibrary(string[] categories, List<IdiomItem> items)
        {
            this.categories = categories ?? new string[0];
            this.items = items ?? new List<IdiomItem>();
            itemsById = new Dictionary<int, IdiomItem>(this.items.Count);
            protectedSendTexts = new HashSet<string>(StringComparer.Ordinal);
            foreach (IdiomItem item in this.items)
            {
                if (item == null) continue;
                itemsById[item.id] = item;
                if (!string.IsNullOrWhiteSpace(item.s)) protectedSendTexts.Add(item.s.Trim());
                if (!string.IsNullOrWhiteSpace(item.i) && !string.IsNullOrWhiteSpace(item.d))
                {
                    protectedSendTexts.Add((item.i + "：" + item.d).Trim());
                }
            }
        }

        public string[] Categories { get { return (string[])categories.Clone(); } }
        public int Count { get { return items.Count; } }

        public static IdiomLibrary LoadEmbedded()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(ResourceName))
            {
                if (stream == null) return null;
                byte[] buf;
                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    buf = ms.ToArray();
                }
                for (int i = 0; i < buf.Length; i++)
                {
                    buf[i] = (byte)(buf[i] ^ MaskKey[i % MaskKey.Length] ^ ((i * 31) & 0xFF));
                }
                string json = Encoding.UTF8.GetString(buf);
                JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                IdiomPackFile parsed = serializer.Deserialize<IdiomPackFile>(json);
                if (parsed == null || parsed.items == null || parsed.items.Count == 0)
                {
                    return null;
                }
                return new IdiomLibrary(parsed.cats, parsed.items);
            }
        }

        public IdiomItem GetById(int id)
        {
            IdiomItem found;
            return itemsById.TryGetValue(id, out found) ? found : null;
        }

        public string[] BuildRandomTenBodies(int categoryIndex, Random rng)
        {
            if (rng == null) rng = new Random();
            List<IdiomItem> pool = new List<IdiomItem>();
            for (int i = 0; i < items.Count; i++)
            {
                if (categoryIndex < 0 || items[i].c == categoryIndex)
                {
                    pool.Add(items[i]);
                }
            }
            if (pool.Count < 10)
            {
                pool = new List<IdiomItem>(items);
            }
            int take = Math.Min(10, pool.Count);
            string[] result = new string[10];
            for (int i = 0; i < take; i++)
            {
                int pick = rng.Next(i, pool.Count);
                IdiomItem tmp = pool[i];
                pool[i] = pool[pick];
                pool[pick] = tmp;
                result[i] = pool[i].s ?? string.Empty;
            }
            for (int i = take; i < 10; i++) result[i] = string.Empty;
            return result;
        }

        public bool ContainsProtectedBody(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return false;
            string trimmed = body.Trim();
            if (protectedSendTexts.Contains(trimmed)) return true;
            // Also guard against "四字成语：" prefix copy of an embedded idiom entry
            int colon = trimmed.IndexOf('：');
            if (colon == 4)
            {
                string head = trimmed.Substring(0, 4);
                foreach (IdiomItem item in items)
                {
                    if (string.Equals(item.i, head, StringComparison.Ordinal))
                    {
                        string tail = trimmed.Substring(5).Trim();
                        if (tail.Length >= 6 && !string.IsNullOrEmpty(item.d) && item.d.StartsWith(tail.TrimEnd('。'), StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        public object ToUiPayload()
        {
            List<object> list = new List<object>(items.Count);
            foreach (IdiomItem x in items)
            {
                list.Add(new
                {
                    id = x.id,
                    c = x.c,
                    i = x.i,
                    p = x.p,
                    d = x.d,
                    s = x.s
                });
            }
            return new
            {
                available = items.Count > 0,
                count = items.Count,
                categories = categories,
                items = list
            };
        }
    }
}
