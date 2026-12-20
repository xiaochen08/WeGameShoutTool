using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

internal static class CacheCompatibilityTests
{
    private static string Sha256(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(stream);
            StringBuilder result = new StringBuilder(digest.Length * 2);
            for (int i = 0; i < digest.Length; i++)
            {
                result.Append(digest[i].ToString("x2"));
            }
            return result.ToString();
        }
    }

    public static int Main(string[] args)
    {
        if (args.Length != 3)
        {
            Console.WriteLine("FAIL expected tool, cache and 7-Zip paths");
            return 1;
        }

        string toolPath = args[0];
        string cachePath = args[1];
        string sevenZipPath = args[2];
        string originalHash = Sha256(cachePath);
        long originalLength = new FileInfo(cachePath).Length;
        DateTime originalWriteTime = File.GetLastWriteTimeUtc(cachePath);
        string source;
        using (FileStream file = File.OpenRead(cachePath))
        using (GZipStream gzip = new GZipStream(file, CompressionMode.Decompress))
        using (StreamReader reader = new StreamReader(gzip, Encoding.UTF8, true))
        {
            source = reader.ReadToEnd();
        }

        Assembly assembly = Assembly.LoadFrom(toolPath);
        Type patcher = assembly.GetType("WeGameShoutTool.Patcher", true);
        MethodInfo patch = patcher.GetMethod("PatchSourceForTesting", BindingFlags.Public | BindingFlags.Static);
        string patched = (string)patch.Invoke(null, new object[] { source });
        if (patched.Contains("__WG_SHOUT_FORCE_V1__") || !patched.Contains("resultUrl"))
        {
            Console.WriteLine("FAIL current cache did not upgrade to strong override");
            return 1;
        }

        MethodInfo compress = patcher.GetMethod("BuildExactLengthGzip", BindingFlags.NonPublic | BindingFlags.Static);
        string runDirectory = Path.Combine(Path.GetTempPath(), "WeGameShoutTool-compat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(runDirectory);
        Action<string> report = delegate(string message) { Console.WriteLine(message); };
        string candidate;
        try
        {
            candidate = (string)compress.Invoke(null, new object[]
            {
                patched,
                originalLength,
                sevenZipPath,
                runDirectory,
                report
            });
        }
        catch (TargetInvocationException exception)
        {
            Exception detail = exception.InnerException ?? exception;
            bool spaceUnavailable = detail is InvalidOperationException
                && (detail.Message.Contains("压缩空间不足") || detail.Message.Contains("没有找到与原缓存完全等长"));
            bool originalUnchanged = File.Exists(cachePath)
                && new FileInfo(cachePath).Length == originalLength
                && File.GetLastWriteTimeUtc(cachePath) == originalWriteTime
                && Sha256(cachePath) == originalHash;
            Console.WriteLine((spaceUnavailable ? "BLOCKED " : "FAIL ") + "exact-length candidate: " + detail.Message);
            Console.WriteLine(originalUnchanged
                ? "PASS original real-cache copy remains byte-for-byte unchanged"
                : "FAIL original real-cache copy changed during candidate generation");
            if (spaceUnavailable && originalUnchanged)
            {
                return 2;
            }
            return 1;
        }
        long targetLength = new FileInfo(cachePath).Length;
        long candidateLength = new FileInfo(candidate).Length;
        Console.WriteLine("TargetLength=" + targetLength);
        Console.WriteLine("CandidateLength=" + candidateLength);
        string candidateSource;
        using (FileStream file = File.OpenRead(candidate))
        using (GZipStream gzip = new GZipStream(file, CompressionMode.Decompress))
        using (StreamReader reader = new StreamReader(gzip, Encoding.UTF8, true))
        {
            candidateSource = reader.ReadToEnd();
        }
        bool complete = candidateSource.Contains("resultUrl")
            && (candidateSource.Contains("t=\"compare\";r(-2)") || candidateSource.Contains("t=\"compare\";R(-2)"))
            && !candidateSource.Contains("__WG_SHOUT_FORCE_V1__")
            && (candidateSource.Contains("Gt.decode") || candidateSource.Contains("On.decode"));
        bool idempotent = (string)patch.Invoke(null, new object[] { candidateSource }) == candidateSource;
        Console.WriteLine(candidateLength == targetLength ? "PASS exact-length strong override candidate" : "FAIL length mismatch");
        Console.WriteLine(complete ? "PASS compressed candidate integrity" : "FAIL compressed candidate integrity");
        Console.WriteLine(idempotent ? "PASS correlated patch remains idempotent" : "FAIL correlated patch changed on reapply");
        return candidateLength == targetLength && complete && idempotent ? 0 : 1;
    }
}
