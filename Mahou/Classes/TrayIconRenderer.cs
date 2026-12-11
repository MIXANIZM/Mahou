using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Mahou {
	/// <summary>
	/// Renders notification-area icons at the real system small-icon size, so they stay sharp at
	/// 125–200% display scaling instead of being stretched from 16×16 by the shell.
	/// </summary>
	internal static class TrayIconRenderer {
		const int MinimumSize = 16;
		const int MaximumSize = 64;
		static Icon defaultIcon, symbolIgnoreIcon;
		static int cachedIconSize;

		/// <summary>Notification-area icon size for the current (system) DPI.</summary>
		internal static int TraySize() {
			var size = SystemInformation.SmallIconSize.Width;
			return Math.Max(MinimumSize, Math.Min(MaximumSize, size));
		}

		/// <summary>First tooltip line.</summary>
		internal const string TooltipTitle = "Mahou (魔法)";
		/// <summary>NotifyIcon.Text limit in .NET Framework (longer text throws).</summary>
		internal const int TooltipLimit = 63;

		/// <summary>
		/// Short multi-line tooltip: title, layout and optional state, each on its own line so the
		/// Windows 11 notification-area tooltip never clips it; always within <see cref="TooltipLimit"/>.
		/// </summary>
		internal static string TooltipText(string title, string layout, string state) {
			var text = String.IsNullOrEmpty(title) ? "Mahou" : title.Trim();
			foreach (var line in new[] { layout, String.IsNullOrEmpty(state) ? null : "[" + state.Trim() + "]" }) {
				if (String.IsNullOrEmpty(line) || line.Trim().Length == 0) continue;
				var room = TooltipLimit - text.Length - 1;
				if (room < 2) break;
				var value = line.Trim();
				if (value.Length > room) value = value.Substring(0, room - 1) + "…";
				text += "\n" + value;
			}
			return text.Length > TooltipLimit ? text.Substring(0, TooltipLimit) : text;
		}

		/// <summary>Native language name of a keyboard layout handle, e.g. "Русский", "English".</summary>
		internal static string LayoutName(uint layout) {
			foreach (var id in new[] { (int)(layout & 0xffff), (int)(layout >> 16) }) {
				if (id <= 0) continue;
				try {
					var culture = new CultureInfo(id);
					if (!culture.IsNeutralCulture && culture.Parent != null && culture.Parent.LCID != CultureInfo.InvariantCulture.LCID)
						culture = culture.Parent;
					var name = culture.NativeName;
					if (String.IsNullOrEmpty(name)) continue;
					return culture.TextInfo.ToUpper(name[0]) + name.Substring(1);
				} catch (ArgumentException) { }
			}
			return "";
		}

		/// <summary>Short upper-case label for a two-letter language name, e.g. "ru" → "RU".</summary>
		internal static string LanguageLabel(string languageName) {
			if (String.IsNullOrEmpty(languageName)) return "?";
			var label = languageName.Trim();
			if (label.Length > 2) label = label.Substring(0, 2);
			return label.ToUpperInvariant();
		}

		static FontFamily LabelFamily() {
			foreach (var name in new[] { "Segoe UI", "Arial" }) {
				try {
					var family = new FontFamily(name);
					if (family.IsStyleAvailable(FontStyle.Bold)) return family;
					family.Dispose();
				} catch (ArgumentException) { }
			}
			return new FontFamily(GenericFontFamilies.SansSerif);
		}

		static bool IsTransparent(Color color) {
			return color.A == 0;
		}

		static double Luminance(Color color) {
			Func<int, double> channel = value => {
				var c = value / 255.0;
				return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
			};
			return 0.2126 * channel(color.R) + 0.7152 * channel(color.G) + 0.0722 * channel(color.B);
		}

		static double ContrastRatio(Color a, Color b) {
			var la = Luminance(a);
			var lb = Luminance(b);
			return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
		}

		/// <summary>True when Windows uses the light theme for the taskbar (Windows 10 1903+).</summary>
		internal static bool TaskbarIsLight() {
			try {
				using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
					@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) {
					var value = key == null ? null : key.GetValue("SystemUsesLightTheme");
					return value is int && (int)value != 0;
				}
			} catch (Exception) {
				return false;
			}
		}

		static GraphicsPath RoundedRectangle(RectangleF bounds, float radius) {
			var path = new GraphicsPath();
			var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
			if (diameter <= 0.5f) {
				path.AddRectangle(bounds);
				return path;
			}
			path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
			path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
			path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
			path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
			path.CloseFigure();
			return path;
		}

		/// <summary>
		/// Text badge: the label is fitted into the icon by its real glyph outline and centered exactly,
		/// so it is never clipped regardless of length, font settings or display scaling.
		/// </summary>
		internal static Bitmap RenderText(string text, Color fore, Color back, int size) {
			return RenderText(text, fore, back, size, TaskbarIsLight());
		}

		internal static Bitmap RenderText(string text, Color fore, Color back, int size, bool taskbarLight) {
			if (String.IsNullOrEmpty(text)) text = "?";
			size = Math.Max(MinimumSize, Math.Min(MaximumSize, size));
			var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
			var transparent = IsTransparent(back);
			using (var g = Graphics.FromImage(bitmap))
			using (var family = LabelFamily())
			using (var textPath = new GraphicsPath()) {
				g.Clear(Color.Transparent);
				g.SmoothingMode = SmoothingMode.AntiAlias;
				g.PixelOffsetMode = PixelOffsetMode.HighQuality;
				g.CompositingQuality = CompositingQuality.HighQuality;

				var taskbar = taskbarLight ? Color.FromArgb(243, 243, 243) : Color.FromArgb(32, 32, 32);
				var inset = Math.Max(0.5f, size / 32f);
				if (!transparent) {
					using (var badge = RoundedRectangle(new RectangleF(inset, inset, size - 2 * inset, size - 2 * inset), size * 0.22f))
					using (var fill = new SolidBrush(Color.FromArgb(255, back))) {
						g.FillPath(fill, badge);
						if (ContrastRatio(back, taskbar) < 1.6) {
							// A badge close to the taskbar color gets a hairline edge so its shape stays visible.
							var edge = taskbarLight ? Color.FromArgb(90, 0, 0, 0) : Color.FromArgb(110, 255, 255, 255);
							using (var pen = new Pen(edge, Math.Max(1f, size / 24f)))
								g.DrawPath(pen, badge);
						}
					}
				} else if (IsTransparent(fore) || ContrastRatio(fore, taskbar) < 3.0) {
					// Without a badge the label sits directly on the taskbar: keep it readable.
					fore = taskbarLight ? Color.FromArgb(28, 28, 28) : Color.White;
				}

				textPath.AddString(text, family, (int)FontStyle.Bold, size, PointF.Empty, StringFormat.GenericTypographic);
				var glyphs = textPath.GetBounds();
				if (glyphs.Width > 0 && glyphs.Height > 0) {
					// One or two letters fill the badge; longer labels shrink to fit its width.
					var maxWidth = size * (transparent && text.Length > 2 ? 0.86f : 0.78f);
					var maxHeight = size * (transparent ? 0.66f : 0.54f);
					var scale = Math.Min(maxWidth / glyphs.Width, maxHeight / glyphs.Height);
					using (var transform = new Matrix()) {
						transform.Translate(size / 2f, size / 2f);
						transform.Scale(scale, scale);
						transform.Translate(-(glyphs.X + glyphs.Width / 2f), -(glyphs.Y + glyphs.Height / 2f));
						textPath.Transform(transform);
					}
					using (var brush = new SolidBrush(Color.FromArgb(255, fore)))
						g.FillPath(brush, textPath);
				}
			}
			return bitmap;
		}

		/// <summary>
		/// Scales an image (flag or icon) to the tray size, centered and aspect-preserving. Exact multiples
		/// use nearest-neighbor so small pixel-art flags stay crisp; a fractional enlargement (125%, 150%)
		/// first enlarges by whole pixels and then smoothly reduces, instead of blurring the small source.
		/// </summary>
		internal static Bitmap RenderImage(Image source, int size) {
			size = Math.Max(MinimumSize, Math.Min(MaximumSize, size));
			if (source == null) return new Bitmap(size, size, PixelFormat.Format32bppArgb);
			var factor = Math.Min((float)size / source.Width, (float)size / source.Height);
			var whole = (int)Math.Ceiling(factor - 0.001);
			if (factor > 1 && Math.Abs(factor - whole) > 0.001) {
				using (var enlarged = Scale(source, Math.Max(source.Width, source.Height) * whole))
					return Scale(enlarged, size);
			}
			return Scale(source, size);
		}

		static Bitmap Scale(Image source, int size) {
			var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
			using (var g = Graphics.FromImage(bitmap)) {
				g.Clear(Color.Transparent);
				var scale = Math.Min((float)size / source.Width, (float)size / source.Height);
				var width = source.Width * scale;
				var height = source.Height * scale;
				var integral = Math.Abs(scale - Math.Round(scale)) < 0.001 && scale >= 1;
				g.InterpolationMode = integral ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
				g.PixelOffsetMode = integral ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
				g.SmoothingMode = SmoothingMode.HighQuality;
				g.CompositingQuality = CompositingQuality.HighQuality;
				var x = (float)Math.Round((size - width) / 2f);
				var y = (float)Math.Round((size - height) / 2f);
				using (var attributes = new ImageAttributes()) {
					attributes.SetWrapMode(WrapMode.TileFlipXY);
					g.DrawImage(source, Rectangle.Round(new RectangleF(x, y, width, height)),
						0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
				}
			}
			return bitmap;
		}

		/// <summary>Returns a bitmap of exactly the tray size (the same instance if it already fits).</summary>
		internal static Bitmap FitToTray(Bitmap source, out bool created) {
			var size = TraySize();
			created = false;
			if (source == null || (source.Width == size && source.Height == size)) return source;
			created = true;
			return RenderImage(source, size);
		}

		static Icon IconFromBitmap(Bitmap bitmap) {
			var handle = bitmap.GetHicon();
			try {
				using (var borrowed = Icon.FromHandle(handle))
					return (Icon)borrowed.Clone();
			} finally {
				WinAPI.DestroyIcon(handle);
			}
		}

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
		static extern IntPtr GetModuleHandle(string moduleName);
		[DllImport("user32.dll", SetLastError = true)]
		static extern IntPtr LoadImage(IntPtr instance, IntPtr name, uint type, int width, int height, uint load);
		const uint ImageIcon = 1;
		/// <summary>Win32 resource id the C# compiler gives the application icon (Mahou.ico).</summary>
		const int ApplicationIconId = 32512;

		/// <summary>
		/// The application icon frame closest above the requested size (Mahou.ico has 16, 32, 48 and 96 px),
		/// or null when the executable has no icon resource.
		/// </summary>
		static Bitmap ApplicationIconBitmap(int size) {
			var frame = size <= 16 ? 16 : size <= 32 ? 32 : size <= 48 ? 48 : 96;
			var handle = LoadImage(GetModuleHandle(null), (IntPtr)ApplicationIconId, ImageIcon, frame, frame, 0);
			if (handle == IntPtr.Zero) return null;
			try {
				using (var icon = Icon.FromHandle(handle))
					return icon.ToBitmap();
			} finally {
				WinAPI.DestroyIcon(handle);
			}
		}

		/// <summary>Recolors the blue Mahou butterfly to the red symbol-ignore variant.</summary>
		internal static Bitmap SymbolIgnoreVariant(Image source) {
			var bitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
			var swap = new ColorMatrix(new[] {
				new float[] { 0.10f, 0.05f, 0.05f, 0, 0 },
				new float[] { 0.40f, 0.22f, 0.18f, 0, 0 },
				new float[] { 0.95f, 0.12f, 0.12f, 0, 0 },
				new float[] { 0, 0, 0, 1, 0 },
				new float[] { 0.10f, 0.02f, 0.02f, 0, 1 },
			});
			using (var g = Graphics.FromImage(bitmap))
			using (var attributes = new ImageAttributes()) {
				g.Clear(Color.Transparent);
				attributes.SetColorMatrix(swap);
				g.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height),
					0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
			}
			return bitmap;
		}

		static void EnsureCache() {
			var size = TraySize();
			if (size == cachedIconSize && defaultIcon != null && symbolIgnoreIcon != null) return;
			// Earlier cached icons are intentionally not disposed: a NotifyIcon or form may still own them.
			Bitmap source = null;
			try {
				source = ApplicationIconBitmap(size);
			} catch (Exception e) {
				Logging.Log("[TrICON] > Application icon could not be loaded: " + e.Message, 1);
			}
			if (source != null) {
				using (source)
				using (var scaled = RenderImage(source, size))
				using (var red = SymbolIgnoreVariant(scaled)) {
					defaultIcon = IconFromBitmap(scaled);
					symbolIgnoreIcon = IconFromBitmap(red);
				}
			} else {
				using (var legacy = Properties.Resources.MahouTrayHD)
				using (var bitmap = legacy.ToBitmap())
				using (var scaled = RenderImage(bitmap, size))
					defaultIcon = IconFromBitmap(scaled);
				using (var legacy = Properties.Resources.MahouSymbolIgnoreMode)
				using (var bitmap = legacy.ToBitmap())
				using (var scaled = RenderImage(bitmap, size))
					symbolIgnoreIcon = IconFromBitmap(scaled);
			}
			cachedIconSize = size;
		}

		/// <summary>Cached default Mahou tray icon at the current tray size. Do not dispose.</summary>
		internal static Icon DefaultIcon {
			get { EnsureCache(); return defaultIcon; }
		}

		/// <summary>Cached symbol-ignore tray icon at the current tray size. Do not dispose.</summary>
		internal static Icon SymbolIgnoreIcon {
			get { EnsureCache(); return symbolIgnoreIcon; }
		}
	}
}
