using System;
using System.IO;
using System.Threading;
using DockClock;

internal static class UpdateTests
{
    static int Main(string[] args)
    {
        int failures = 0;

        failures += Equal("parse V1.0.1", "1.0.1", Updater.ParseTag("V1.0.1"));
        failures += Equal("parse v2.3", "2.3.0", Updater.ParseTag("v2.3"));
        failures += Equal("parse 1.0.1-beta.2", "1.0.1", Updater.ParseTag("1.0.1-beta.2"));
        failures += Equal("parse 1.2.3.4", "1.2.3", Updater.ParseTag("1.2.3.4"));
        failures += Equal("parse invalid", null, Updater.ParseTag("release"));
        failures += True("1.0.1 is newer than 1.0.0", Updater.ParseTag("v1.0.1") > Updater.ParseTag("1.0.0"));
        failures += True("1.0.0 equals 1.0.0", Updater.ParseTag("V1.0.0") == new Version(1, 0, 0));

        bool online = Has(args, "--online") || Has(args, "--download");
        if (!online)
        {
            Console.WriteLine(failures == 0 ? "offline tests passed" : failures + " test(s) failed");
            return failures == 0 ? 0 : 1;
        }

        string error;
        UpdateInfo info = Updater.Check(new Version(0, 0, 1), out error);
        if (error != null)
        {
            Console.WriteLine("FAIL online check: " + error);
            return 1;
        }
        if (info == null)
        {
            Console.WriteLine("FAIL online check: no newer release found (publish a release with a V tag)");
            return 1;
        }
        Console.WriteLine("online: latest=" + info.Tag + " notes=" + (info.Notes ?? "").Length + " chars" +
            " asset=" + (info.HasInstaller ? info.AssetName + " (" + info.AssetSize + " bytes)" : "<none>"));
        Console.WriteLine("asset api url: " + (info.AssetApiUrl ?? "<null>"));
        if (info.Version <= new Version(0, 0, 1))
        {
            Console.WriteLine("FAIL online check: version was not newer");
            failures++;
        }
        if (!Has(args, "--download")) return failures == 0 ? 0 : 1;

        if (!info.HasInstaller)
        {
            Console.WriteLine("FAIL download: latest release has no installer asset");
            return 1;
        }

        string directory = Path.Combine(Path.GetTempPath(), "DockClockUpdateTest");
        Console.WriteLine("temp: " + directory);
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, info.AssetName);
        int reported = -1;
        try
        {
            Updater.Download(info, path, delegate (int percent)
            {
                if (percent == 100 || percent >= reported + 25)
                {
                    reported = percent;
                    Console.WriteLine("download " + percent + "%");
                }
            }, CancellationToken.None);
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL download: " + ex.GetType().FullName + ": " + ex.Message);
            return 1;
        }
        FileInfo file = new FileInfo(path);
        Console.WriteLine("downloaded: " + file.FullName + " (" + file.Length + " bytes)");
        if (file.Length != info.AssetSize)
        {
            Console.WriteLine("FAIL download: size mismatch");
            failures++;
        }
        Console.WriteLine(failures == 0 ? "online tests passed" : failures + " test(s) failed");
        return failures == 0 ? 0 : 1;
    }

    static bool Has(string[] args, string flag)
    {
        return Array.IndexOf(args, flag) >= 0;
    }

    static int Equal(string name, string expected, Version actual)
    {
        string text = actual == null ? null : actual.ToString();
        bool ok = expected == null ? text == null : string.Equals(expected, text, StringComparison.Ordinal);
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + " => " + (text ?? "<null>"));
        return ok ? 0 : 1;
    }

    static int True(string name, bool value)
    {
        Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        return value ? 0 : 1;
    }
}
