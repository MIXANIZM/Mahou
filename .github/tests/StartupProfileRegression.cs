using System;
using System.Reflection;
using System.Runtime.InteropServices;

static class StartupProfileRegression {
    static int failures;
    static Type paths;
    static Type startup;
    const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CommandLineToArgvW(string commandLine, out int count);
    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);

    static void Check(bool condition, string message) {
        if (condition) return;
        failures++;
        Console.Error.WriteLine("FAIL: " + message);
    }

    static string[] Split(string commandLine) {
        int count;
        var argv = CommandLineToArgvW(commandLine, out count);
        if (argv == IntPtr.Zero) throw new InvalidOperationException("CommandLineToArgvW failed");
        try {
            var result = new string[count];
            for (var i = 0; i < count; i++)
                result[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size));
            return result;
        } finally {
            LocalFree(argv);
        }
    }

    static void SetProfile(bool custom, string root) {
        paths.GetProperty("UsesCustomPath", Any).SetValue(null, custom, null);
        paths.GetProperty("DataRoot", Any).SetValue(null, root, null);
    }

    static string Call(Type type, string name, params object[] args) {
        return (string)type.GetMethod(name, Any).Invoke(null, args);
    }

    static string ParsedProfile(string[] argv) {
        // Program arguments exclude argv[0], exactly as Main(string[] args) receives them.
        var args = new string[argv.Length - 1];
        Array.Copy(argv, 1, args, 0, args.Length);
        return Call(paths, "ParseCustomDirectory", new object[] { args });
    }

    static void CheckCustomProfile(string root) {
        SetProfile(true, root);
        var command = Call(startup, "BuildCommand");
        var argv = Split(command);
        Check(argv.Length == 3, "startup command must have exe, /C and folder: " + command);
        Check(argv.Length > 0 && argv[0].EndsWith("Mahou.exe", StringComparison.OrdinalIgnoreCase),
            "startup command must start with Mahou.exe: " + command);
        Check(ParsedProfile(argv) == root, "startup command must reopen profile [" + root + "]: " + command);

        var restart = Call(paths, "RestartArguments", 4321);
        var restartArgv = Split("Mahou.exe " + restart);
        Check(restartArgv.Length == 4 && restartArgv[1] == "--restart-wait=4321",
            "restart must keep the wait argument first: " + restart);
        Check(ParsedProfile(restartArgv) == root, "restart must reopen profile [" + root + "]: " + restart);
    }

    static void CheckDefaultProfile() {
        SetProfile(false, @"C:\Users\Someone\AppData\Roaming\MIXANIZM Mahou");
        Check(Call(paths, "ProfileArguments") == "", "default profile must not add /C");
        var command = Call(startup, "BuildCommand");
        Check(command.StartsWith("\"") && command.EndsWith("Mahou.exe\"") && Split(command).Length == 1,
            "default startup command must stay the quoted executable only: " + command);
        Check(Call(paths, "RestartArguments", 7) == "--restart-wait=7", "default restart arguments");
    }

    static void CheckQuoting() {
        foreach (var value in new[] { "", "plain", "with space", @"C:\dir\", @"C:\a b\\", "quote\"inside", @"back\""slash", @"\\server\share\" }) {
            var argv = Split("x " + Call(paths, "QuoteArgument", value));
            Check(argv.Length == 2 && argv[1] == value, "quoting must round-trip [" + value + "]");
        }
    }

    static int Main(string[] args) {
        if (args.Length != 1) {
            Console.Error.WriteLine("Usage: StartupProfileRegression <Mahou.exe>");
            return 2;
        }
        var assembly = Assembly.LoadFrom(args[0]);
        paths = assembly.GetType("Mahou.UserDataPaths", true);
        startup = assembly.GetType("Mahou.StartupManager", true);
        CheckQuoting();
        CheckDefaultProfile();
        foreach (var root in new[] {
            @"W:\AGZ\Temp\Projects\mahou\AGZ-MAH-0024-artifact\stage-a\profile",
            @"C:\Path With Spaces\профиль Mahou",
            @"W:\",
            @"\\server\share\Mahou profile\" })
            CheckCustomProfile(root);
        if (failures > 0) {
            Console.Error.WriteLine("Startup profile regression failed: " + failures);
            return 1;
        }
        Console.WriteLine("Startup profile regression passed.");
        return 0;
    }
}
