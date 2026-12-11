using System;
using System.Drawing;
using System.Reflection;

static class TrayIconRenderingRegression {
    static int failures;
    static Type renderer;

    static void Check(bool condition, string message) {
        if (condition) return;
        failures++;
        Console.Error.WriteLine("FAIL: " + message);
    }

    static MethodInfo Method(string name, params Type[] types) {
        var method = renderer.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
            null, types, null);
        if (method == null) throw new MissingMethodException(renderer.FullName, name);
        return method;
    }

    static Bitmap RenderText(string text, Color fore, Color back, int size, bool light) {
        return (Bitmap)Method("RenderText", typeof(string), typeof(Color), typeof(Color), typeof(int), typeof(bool))
            .Invoke(null, new object[] { text, fore, back, size, light });
    }

    static Bitmap RenderImage(Image source, int size) {
        return (Bitmap)Method("RenderImage", typeof(Image), typeof(int)).Invoke(null, new object[] { source, size });
    }

    static string Tooltip(string title, string layout, string state) {
        return (string)Method("TooltipText", typeof(string), typeof(string), typeof(string))
            .Invoke(null, new object[] { title, layout, state });
    }

    static string LayoutName(uint layout) {
        return (string)Method("LayoutName", typeof(uint)).Invoke(null, new object[] { layout });
    }

    static string Label(string name) {
        return (string)Method("LanguageLabel", typeof(string)).Invoke(null, new object[] { name });
    }

    // Bounding box of pixels where the label color dominates (pure red label on a blue/transparent field).
    static Rectangle LabelBounds(Bitmap bitmap) {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++) {
                var p = bitmap.GetPixel(x, y);
                if (p.A < 64 || p.R < 128 || p.R < p.B + 64) continue;
                left = Math.Min(left, x); right = Math.Max(right, x);
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
            }
        return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }

    static void CheckLabelsFit() {
        var labels = new[] { "RU", "EN", "ENG", "Ру", "?", "WWWW", "日本" };
        var backs = new[] { Color.FromArgb(0, 64, 160), Color.Transparent };
        foreach (var size in new[] { 16, 20, 24, 32, 40, 48 })
            foreach (var label in labels)
                foreach (var back in backs)
                    foreach (var light in new[] { false, true }) {
                        var name = label + "/" + size + "/" + (back.A == 0 ? "transparent" : "badge") + "/" + (light ? "light" : "dark");
                        using (var bitmap = RenderText(label, Color.Red, back, size, light)) {
                            Check(bitmap.Width == size && bitmap.Height == size, name + ": wrong bitmap size " + bitmap.Size);
                            var bounds = LabelBounds(bitmap);
                            Check(!bounds.IsEmpty, name + ": label not drawn");
                            if (bounds.IsEmpty) continue;
                            Check(bounds.Left >= 1 && bounds.Top >= 1 && bounds.Right <= size - 1 && bounds.Bottom <= size - 1,
                                name + ": label touches or crosses the icon edge " + bounds);
                            var horizontal = Math.Abs(bounds.Left - (size - bounds.Right));
                            var vertical = Math.Abs(bounds.Top - (size - bounds.Bottom));
                            Check(horizontal <= 2 && vertical <= 2, name + ": label not centered " + bounds);
                            Check(bounds.Height >= size * 0.40 || bounds.Width >= size * 0.65, name + ": label too small " + bounds);
                            if (back.A == 0) {
                                Check(bitmap.GetPixel(0, 0).A == 0 && bitmap.GetPixel(size - 1, size - 1).A == 0,
                                    name + ": transparent mode must keep transparent corners");
                            } else {
                                Check(bitmap.GetPixel(0, 0).A < 128, name + ": badge corners must be rounded");
                                Check(bitmap.GetPixel(size / 2, 3).A == 255, name + ": badge must be opaque");
                            }
                        }
                    }
    }

    static void CheckTransparentContrast() {
        using (var dark = RenderText("RU", Color.Black, Color.Transparent, 32, false))
        using (var light = RenderText("RU", Color.White, Color.Transparent, 32, true)) {
            Check(MaxBrightness(dark) > 200, "black label on a dark taskbar must be switched to a light color");
            Check(MinBrightness(light) < 60, "white label on a light taskbar must be switched to a dark color");
        }
        using (var kept = RenderText("RU", Color.White, Color.Transparent, 32, false))
            Check(MaxBrightness(kept) > 200, "readable label color must be kept");
    }

    static int MaxBrightness(Bitmap bitmap) {
        var max = 0;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++) {
                var p = bitmap.GetPixel(x, y);
                if (p.A == 255) max = Math.Max(max, (p.R + p.G + p.B) / 3);
            }
        return max;
    }

    static int MinBrightness(Bitmap bitmap) {
        var min = 255;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++) {
                var p = bitmap.GetPixel(x, y);
                if (p.A == 255) min = Math.Min(min, (p.R + p.G + p.B) / 3);
            }
        return min;
    }

    static void CheckImageScaling() {
        using (var flag = new Bitmap(16, 16)) {
            for (var y = 0; y < 16; y++)
                for (var x = 0; x < 16; x++)
                    flag.SetPixel(x, y, y < 8 ? Color.White : Color.FromArgb(213, 43, 30));
            foreach (var size in new[] { 16, 20, 24, 32, 48 })
                using (var scaled = RenderImage(flag, size)) {
                    Check(scaled.Width == size && scaled.Height == size, "flag scaled to wrong size at " + size);
                    Check(scaled.GetPixel(size / 2, 1).ToArgb() == Color.White.ToArgb(), "flag top color lost at " + size);
                    Check(scaled.GetPixel(size / 2, size - 2).ToArgb() == Color.FromArgb(213, 43, 30).ToArgb(),
                        "flag bottom color lost at " + size);
                }
            using (var doubled = RenderImage(flag, 32))
                Check(doubled.GetPixel(0, 15).ToArgb() == Color.White.ToArgb() && doubled.GetPixel(0, 16).ToArgb() != Color.White.ToArgb(),
                    "2x flag scaling must stay pixel-sharp");
        }
        using (var wide = new Bitmap(20, 10)) {
            using (var g = Graphics.FromImage(wide)) g.Clear(Color.Lime);
            using (var scaled = RenderImage(wide, 32)) {
                Check(scaled.GetPixel(16, 2).A == 0 && scaled.GetPixel(16, 16).A == 255, "non-square image must be letterboxed and centered");
            }
        }
    }

    static void CheckTooltip() {
        var title = "Mahou (魔法)";
        var text = Tooltip(title, "Русский", null);
        Check(text == title + "\nРусский", "tooltip layout line: " + text);
        text = Tooltip(title, "Русский", "Отключено");
        Check(text == title + "\nРусский\n[Отключено]", "tooltip state line: " + text);
        text = Tooltip(title, new string('x', 200), new string('y', 200));
        Check(text.Length <= 63, "tooltip must fit the NotifyIcon limit: " + text.Length);
        Check(text.StartsWith(title + "\n"), "tooltip must keep its title");
        Check(Tooltip(title, "", "").Equals(title), "empty lines must be omitted");
        foreach (var line in Tooltip(title, "English", "Disabled").Split('\n'))
            Check(line.Length <= 32, "tooltip lines must stay short: " + line);
    }

    static void CheckNames() {
        Check(LayoutName(0x04190419) == "Русский", "Russian layout name: " + LayoutName(0x04190419));
        Check(LayoutName(0x04090409) == "English", "English layout name: " + LayoutName(0x04090409));
        Check(LayoutName(0) == "", "unknown layout must give an empty name");
        Check(Label("ru") == "RU" && Label("rus") == "RU" && Label("") == "?", "language label");
    }

    static int Main(string[] args) {
        if (args.Length != 1) {
            Console.Error.WriteLine("Usage: TrayIconRenderingRegression <Mahou.exe>");
            return 2;
        }
        var assembly = Assembly.LoadFrom(args[0]);
        renderer = assembly.GetType("Mahou.TrayIconRenderer", true);
        CheckLabelsFit();
        CheckTransparentContrast();
        CheckImageScaling();
        CheckTooltip();
        CheckNames();
        if (failures > 0) {
            Console.Error.WriteLine("Tray icon rendering regression failed: " + failures);
            return 1;
        }
        Console.WriteLine("Tray icon rendering regression passed.");
        return 0;
    }
}
