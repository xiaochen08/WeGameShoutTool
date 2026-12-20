using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using WeGameShoutTool;

internal static class SecondRoundCacheTests
{
    private static int failures;
    private static int passed;
    private static int blocked;

    private static void Check(bool condition, string message)
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + message);
        if (!condition)
        {
            failures++;
        }
        else
        {
            passed++;
        }
    }

    private static string FixtureSource(int entropyLength)
    {
        StringBuilder entropy = new StringBuilder(entropyLength);
        using (SHA256 sha = SHA256.Create())
        {
            int index = 0;
            while (entropy.Length < entropyLength)
            {
                byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes("cache-fixture-" + index));
                for (int i = 0; i < digest.Length; i++)
                {
                    entropy.Append(digest[i].ToString("x2"));
                }
                index++;
            }
        }
        return "import{j as je,k as Kt,l as zt,m as Gt,n as ft}from\"./_plugin-vue_export-helper.D4x_7wIb.js\";"
            + "const S=()=>{const a=je(()=>Kt(),[]),b=je(()=>zt(),null,{});return[a,b]},Ln=!1;"
            + "function setup(){const A={value:[]},e=p=>!0,c={value:{title:'x',key:1,contents:['a']}},qe={info:x=>x};"
            + "const I=()=>{const p={},x={title:c.value.title,key:c.value.key,...c.value.contents.reduce((W,ee,we)=>({...W,[we]:ee}),p)};ft(x)};return[e,I]}"
            + "ct(()=>{no(\"setting\"),U(),o()});/*SAMPLE:" + entropy + "*/";
    }

    private static void WriteGzip(string path, string source)
    {
        using (FileStream file = File.Create(path))
        using (GZipStream gzip = new GZipStream(file, CompressionMode.Compress))
        using (StreamWriter writer = new StreamWriter(gzip, new UTF8Encoding(false)))
        {
            writer.Write(source);
        }
    }

    private static string ReadGzip(string path)
    {
        using (FileStream file = File.OpenRead(path))
        using (GZipStream gzip = new GZipStream(file, CompressionMode.Decompress))
        using (StreamReader reader = new StreamReader(gzip, Encoding.UTF8, true))
        {
            return reader.ReadToEnd();
        }
    }

    private static string Sha256(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create())
        {
            StringBuilder result = new StringBuilder();
            byte[] digest = sha.ComputeHash(stream);
            for (int i = 0; i < digest.Length; i++)
            {
                result.Append(digest[i].ToString("x2"));
            }
            return result.ToString();
        }
    }

    private static string CompressGzip(string source, string sevenZip, string directory, string name)
    {
        File.WriteAllText(Path.Combine(directory, "payload.js"), source, new UTF8Encoding(false));
        ProcessStartInfo start = new ProcessStartInfo
        {
            FileName = sevenZip,
            WorkingDirectory = directory,
            Arguments = "a -tgzip -mx=9 -mmt=off \"" + name + "\" \"payload.js\" -y",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (Process process = Process.Start(start))
        {
            process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException("7-Zip 压缩失败：" + error);
            }
        }
        return Path.Combine(directory, name);
    }

    private static string CompressUnpadded(string source, string sevenZip, string directory, string name)
    {
        string unpaddedSource = Regex.Replace(source, "(?:\\r?\\n)?/\\*CACHEPAD:.*?\\*/\\s*$", string.Empty, RegexOptions.Singleline);
        return CompressGzip(unpaddedSource, sevenZip, directory, name);
    }

    private static void CheckLegacyPaddingAccounting(string sevenZip, string root)
    {
        string directory = Path.Combine(root, "legacy-padding");
        Directory.CreateDirectory(directory);
        string source = FixtureSource(1500) + "\n/*CACHEPAD:" + new string('x', 128) + "*/";
        string patched = Patcher.PatchSourceForTesting(source);
        string withHistoricalPadding = CompressGzip(patched, sevenZip, directory, "with-historical-padding.gz");
        string withoutHistoricalPadding = Regex.Replace(
            patched,
            "(?:\\r?\\n)?/\\*CACHEPAD:.*?\\*/\\s*$",
            string.Empty,
            RegexOptions.Singleline);
        string normalized = CompressGzip(withoutHistoricalPadding, sevenZip, directory, "without-historical-padding.gz");
        string measuredUnpadded = CompressUnpadded(patched, sevenZip, directory, "measured-unpadded.gz");
        Check(new FileInfo(withHistoricalPadding).Length > new FileInfo(normalized).Length
            && new FileInfo(measuredUnpadded).Length == new FileInfo(normalized).Length,
            "unpadded measurement excludes an older trailing CACHEPAD comment");
    }

    private static void CheckSample(string sevenZip, string root, int index, int entropyLength)
    {
        RunSample(sevenZip, root, index, null, FixtureSource(entropyLength), false);
    }

    private static void RunSample(string sevenZip, string root, int index, string sourceCachePath, string fixtureSource, bool realSample)
    {
        try
        {
            CheckCacheSample(sevenZip, root, index, sourceCachePath, fixtureSource, realSample);
        }
        catch (Exception ex)
        {
            Exception detail = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            Console.WriteLine("REAL/SAMPLE_ERROR Sample=" + index + " Result=FAIL Error=" + detail.GetType().Name + " - " + detail.Message);
            Check(false, "sample " + index + " completes all cache checks");
        }
    }

    private static void CheckCacheSample(string sevenZip, string root, int index, string sourceCachePath, string fixtureSource, bool realSample)
    {
        string sampleDirectory = Path.Combine(root, "sample-" + index);
        Directory.CreateDirectory(sampleDirectory);
        string cache = Path.Combine(sampleDirectory, "f_" + index.ToString("D6") + ".cache");
        string sourceHashBefore = null;
        long sourceLengthBefore = 0;
        DateTime sourceWriteBefore = DateTime.MinValue;
        string source;
        if (realSample)
        {
            FileInfo sourceInfo = new FileInfo(sourceCachePath);
            sourceHashBefore = Sha256(sourceCachePath);
            sourceLengthBefore = sourceInfo.Length;
            sourceWriteBefore = sourceInfo.LastWriteTimeUtc;
            File.Copy(sourceCachePath, cache, false);
            source = ReadGzip(cache);
        }
        else
        {
            source = fixtureSource;
            WriteGzip(cache, source);
        }
        byte[] originalBytes = File.ReadAllBytes(cache);
        string originalHash = Sha256(cache);
        string resourceId = Convert.ToBase64String(SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(source))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        string patched = Patcher.PatchSourceForTesting(source);
        string unpadded = CompressUnpadded(patched, sevenZip, sampleDirectory, "unpadded.gz");
        long targetLength = new FileInfo(cache).Length;
        long unpaddedLength = new FileInfo(unpadded).Length;
        MethodInfo exactLength = typeof(Patcher).GetMethod("BuildExactLengthGzip", BindingFlags.Static | BindingFlags.NonPublic);
        string candidate;
        try
        {
            candidate = (string)exactLength.Invoke(null, new object[]
            {
                patched,
                targetLength,
                sevenZip,
                sampleDirectory,
                new Action<string>(message => Console.WriteLine("SAMPLE " + index + " " + message))
            });
        }
        catch (Exception ex)
        {
            Exception detail = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            bool sourceUnchangedOnFailure = !realSample || (File.Exists(sourceCachePath)
                && new FileInfo(sourceCachePath).Length == sourceLengthBefore
                && new FileInfo(sourceCachePath).LastWriteTimeUtc == sourceWriteBefore
                && Sha256(sourceCachePath) == sourceHashBefore);
            bool blockedByCapacity = realSample
                && detail is InvalidOperationException
                && detail.Message.Contains("压缩空间不足");
            Console.WriteLine((realSample ? "REAL_COPY " : "SIMULATED ")
                + "Sample=" + index + " ResourceId=" + resourceId
                + " OriginalBytes=" + targetLength
                + " UnpaddedBytes=" + unpaddedLength
                + " CandidateBytes=UNAVAILABLE Result=" + (blockedByCapacity ? "BLOCKED_CAPACITY" : "NO_EXACT_LENGTH")
                + " Error=" + detail.Message);
            if (blockedByCapacity)
            {
                blocked++;
            }
            else
            {
                Check(false, "sample " + index + " can generate an exact-length candidate");
            }
            Check(Sha256(cache) == originalHash && File.ReadAllBytes(cache).Length == originalBytes.Length,
                "sample " + index + " original cache copy stays unchanged after a failed candidate");
            if (realSample)
            {
                Check(sourceUnchangedOnFailure, "sample " + index + " real source cache stays unchanged after a failed candidate");
            }
            return;
        }
        string candidateSource = ReadGzip(candidate);
        string secondCandidate = (string)exactLength.Invoke(null, new object[]
        {
            candidateSource,
            new FileInfo(cache).Length,
            sevenZip,
            sampleDirectory,
            new Action<string>(_ => { })
        });
        string secondSource = ReadGzip(secondCandidate);
        bool lengthMatches = new FileInfo(candidate).Length == new FileInfo(cache).Length;
        bool complete = candidateSource.Contains("resultUrl")
            && (candidateSource.Contains("Gt.decode") || candidateSource.Contains("On.decode"))
            && !candidateSource.Contains("__WG_SHOUT_FORCE_V1__")
            && candidateSource.Contains("Date.now()-start>=");
        bool idempotent = Patcher.PatchSourceForTesting(candidateSource) == candidateSource && secondSource == candidateSource;
        bool originalUnchanged = Sha256(cache) == originalHash && File.ReadAllBytes(cache).Length == originalBytes.Length;
        bool sourceUnchanged = !realSample || (File.Exists(sourceCachePath)
            && new FileInfo(sourceCachePath).Length == sourceLengthBefore
            && new FileInfo(sourceCachePath).LastWriteTimeUtc == sourceWriteBefore
            && Sha256(sourceCachePath) == sourceHashBefore);
        Console.WriteLine((realSample ? "REAL_COPY " : "SIMULATED ")
            + "Sample=" + index + " ResourceId=" + resourceId
            + " OriginalBytes=" + targetLength
            + " UnpaddedBytes=" + unpaddedLength
            + " CandidateBytes=" + new FileInfo(candidate).Length
            + " Result=" + (lengthMatches && complete && idempotent && originalUnchanged && sourceUnchanged ? "PASS" : "FAIL"));
        Check(lengthMatches, "sample " + index + " candidate keeps the original compressed length");
        Check(complete, "sample " + index + " candidate decompresses to the complete correlated page script");
        Check(idempotent, "sample " + index + " repeated patching remains idempotent");
        Check(originalUnchanged, "sample " + index + " original cache bytes remain unchanged");
        if (realSample)
        {
            Check(sourceUnchanged, "sample " + index + " real source cache stays unchanged");
        }
    }

    public static int Main(string[] args)
    {
        string sevenZip = args.Length > 0 ? args[0] : Path.Combine(Directory.GetCurrentDirectory(), "dist", "runtime", "7z.exe");
        if (!File.Exists(sevenZip))
        {
            Console.WriteLine("BLOCKED 7-Zip executable is missing: " + sevenZip);
            return 2;
        }
        string root = Path.Combine(Path.GetTempPath(), "WeGameShoutTool-cache-second-round-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        CheckLegacyPaddingAccounting(sevenZip, root);
        CheckSample(sevenZip, root, 1, 50000);
        CheckSample(sevenZip, root, 2, 70000);
        for (int i = 1; i < args.Length; i++)
        {
            RunSample(sevenZip, root, i + 2, args[i], null, true);
        }
        Console.WriteLine("SECOND ROUND CACHE SUMMARY pass=" + passed + " fail=" + failures + " blocked=" + blocked);
        return failures > 0 ? 1 : (blocked > 0 ? 2 : 0);
    }
}
