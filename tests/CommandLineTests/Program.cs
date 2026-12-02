using System;
using System.Drawing;
using Wakudori;

// コマンドラインの引数(H21)
internal static class CommandLineTests
{
    private static int failed;

    private static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failed++;
    }

    private static CommandLineArgs P(out string error, params string[] args)
    {
        return CommandLineArgs.Parse(args, out error);
    }

    private static int Main()
    {
        string e;
        CommandLineArgs o = P(out e, "--capture", "測定結果");
        Check("capture only", o != null && e == null && o.Capture == "測定結果" && o.Out == null && !o.Clipboard && !o.List);
        o = P(out e, "--out", @"C:\work\a.png", "--capture", "A", "--clipboard");
        Check("capture out clipboard any order", o != null && o.Capture == "A" && o.Out == @"C:\work\a.png" && o.Clipboard);
        o = P(out e, "--list");
        Check("list", o != null && o.List && o.Capture == null);

        Check("none", P(out e) == null && e == "--captureか--listを指定してください.");
        Check("clipboard only", P(out e, "--clipboard") == null && e != null);
        Check("capture missing value", P(out e, "--capture") == null && e == "--captureのあとに範囲名を書いてください.");
        Check("capture empty value", P(out e, "--capture", "") == null && e != null);
        Check("out missing value", P(out e, "--capture", "A", "--out") == null && e == "--outのあとにファイルを書いてください.");
        Check("two captures", P(out e, "--capture", "A", "--capture", "B") == null && e != null);
        Check("two outs", P(out e, "--capture", "A", "--out", "a.png", "--out", "b.png") == null && e != null);
        Check("unknown", P(out e, "--capture", "A", "--foo") == null && e == "知らない引数です: --foo");
        Check("list with capture", P(out e, "--list", "--capture", "A") == null && e != null);
        Check("name like option", P(out e, "--capture", "--list") != null);

        Rectangle[] two = { new Rectangle(0, 0, 1920, 1080), new Rectangle(1920, 0, 2560, 1440) };
        Check("onscreen: inside", CommandLineArgs.IsOnScreen(new Rectangle(100, 100, 300, 200), two));
        Check("onscreen: spans two", CommandLineArgs.IsOnScreen(new Rectangle(1800, 100, 300, 200), two));
        Check("onscreen: edge", CommandLineArgs.IsOnScreen(new Rectangle(0, 0, 1920, 1080), two));
        Check("onscreen: below short monitor", !CommandLineArgs.IsOnScreen(new Rectangle(1800, 1000, 300, 200), two));
        Check("onscreen: left of all", !CommandLineArgs.IsOnScreen(new Rectangle(-10, 0, 100, 100), two));
        Check("onscreen: empty", !CommandLineArgs.IsOnScreen(new Rectangle(10, 10, 0, 10), two));

        Console.WriteLine(failed == 0 ? "ALL PASS" : failed + " FAILED");
        return failed == 0 ? 0 : 1;
    }
}
