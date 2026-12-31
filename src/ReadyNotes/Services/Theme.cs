using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using ReadyNotes.Core;
using ReadyNotes.Documents;

namespace ReadyNotes.Services;

/// <summary>The app's colors: light, dark or as Windows has it, or those of an old letter: one dark theme and the light ones in Pages.</summary>
public static class Theme
{
    public static bool IsDark { get; private set; }
    public static event Action? Changed;

    private static AppTheme _wanted;
    private static bool _listening;

    // Old letters: candle light on walnut and leather, and notes on aged paper in brown ink
    private static readonly Color Walnut = Rgb(0x2B1A0F), Leather = Rgb(0x3E2817), Night = Rgb(0x1D1007), Cream = Rgb(0xF4E2C8), Candle = Rgb(0xDDA35C);

    /// <summary>A light theme in the colors of the same letter. The rest of its colors are mixed from these.</summary>
    private sealed record Page(int Back, int Strip, int Tab, int TabOn, int PaperLit, int Paper, int PaperEdge, int Accent, int Link, Color Ink, double Dim = 0.22);

    private static readonly Dictionary<AppTheme, Page> Pages = new()
    {
        // Cream paper and old gold
        [AppTheme.Parchment] = new(0xF7F0E1, 0xEEE3CB, 0xFAF5EA, 0xFFFDF8, 0xFFFCF5, 0xFCF6E8, 0xF6ECD5, 0x876319, 0x8A4B14, NoteColor.SepiaInk),
        // The same paper after more years, and one step further
        [AppTheme.AgedParchment] = new(0xEDE2CA, 0xE1D2B1, 0xF3EAD7, 0xFCF7EA, 0xF9F1DE, 0xF5EBD3, 0xEBDDBD, 0x7A5712, 0x7E420F, NoteColor.SepiaInk),
        [AppTheme.Papyrus] = new(0xDFD1B0, 0xD0BF97, 0xE8DDC3, 0xF7EED8, 0xF1E6CB, 0xECDFC0, 0xE0CFA7, 0x664808, 0x6E380B, NoteColor.SepiaInk, 0.14),
        // The warm yellow around the flame
        [AppTheme.Candlelight] = new(0xFCEFCB, 0xF7DE9E, 0xFDF4DA, 0xFFFDF5, 0xFFFBEC, 0xFFF5D9, 0xFBE8B4, 0x945A00, 0x9A4A00, NoteColor.SepiaInk),
        // Ivory with the red of the seal
        [AppTheme.Wax] = new(0xF8F1EE, 0xEEDDD8, 0xFBF6F4, 0xFFFDFC, 0xFFFDFB, 0xFDF8F4, 0xF8EDE7, 0x9C3A30, 0x9C3A30, NoteColor.WaxInk),
        // The grey of the feather and the blue-black of the ink
        [AppTheme.Quill] = new(0xEFF0F0, 0xDCDFE2, 0xF6F7F7, 0xFFFFFF, 0xFFFEFB, 0xFBFAF5, 0xF3F0E7, 0x3C526B, 0x2C5A8C, NoteColor.QuillInk),
    };

    private static ResourceDictionary? _tint;

    public static void Use(AppTheme wanted)
    {
        _wanted = wanted;
        if (!_listening)
        {
            _listening = true;
            SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle) Application.Current?.Dispatcher.BeginInvoke(() => Apply());
            };
        }
        Apply(true);
    }

    private static bool WindowsIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is 0;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    private static void Apply(bool always = false)
    {
        bool letters = _wanted == AppTheme.Letters;
        var page = Pages.GetValueOrDefault(_wanted);
        bool dark = letters || _wanted == AppTheme.Dark || _wanted == AppTheme.System && WindowsIsDark();
        if (!always && dark == IsDark) return;
        IsDark = dark;
        var app = Application.Current;
        if (_tint != null) { app.Resources.MergedDictionaries.Remove(_tint); _tint = null; }
        app.Resources.Remove(typeof(ContextMenu));
        app.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
        Menus(app);
        var accent = letters ? Candle : page != null ? Rgb(page.Accent) : dark ? SystemColors.AccentColorLight2 : SystemColors.AccentColorDark1;
        if (letters) app.Resources.MergedDictionaries.Add(_tint = Tint(app.Resources, accent, OnWood));
        else if (page != null) app.Resources.MergedDictionaries.Add(_tint = Tint(app.Resources, accent, c => OnPaper(c, page)));
        void Set(string key, string light, string night, string letter) => app.Resources[key] = Brush((Color)ColorConverter.ConvertFromString(letters ? letter : dark ? night : light));
        void Of(string key, Color c) => app.Resources[key] = Brush(c);

        Set("App.Back", "#F3F3F5", "#202024", "#2B1A0F");
        Set("App.Strip", "#E9E9ED", "#18181B", "#1D1007");
        Set("App.Paper", "#FFFFFF", "#1E1E21", "#F3DFBF");
        Set("App.Tab", "#F6F6F8", "#29292E", "#432A17");
        Set("App.TabNow", "#FFFFFF", "#3B3B43", "#543620");
        Set("App.TabOn", "#FFFFFF", "#3B3B43", "#F0D7B1");
        Set("App.TabOnText", "#1C1C1E", "#E4E4E7", "#2E1A0C");
        Set("App.Text", "#1C1C1E", "#E4E4E7", "#F4E2C8");
        Set("App.Dim", "#62626B", "#A0A0AA", "#C5A37A");
        Set("App.Line", "#D9D9DF", "#36363C", "#543A25");
        Set("App.Hover", "#14000000", "#17FFFFFF", "#1FF4DBBA");
        Set("App.Pressed", "#24000000", "#28FFFFFF", "#33F4DBBA");
        Set("App.Good", "#2C7A3F", "#6CC583", "#A9BC6C");
        Set("App.Bad", "#B3261E", "#FF8A80", "#F0937C");
        Of("App.Accent", accent);
        Of("App.AccentSoft", Color.FromArgb(dark ? (byte)70 : (byte)44, accent.R, accent.G, accent.B));
        Of("App.OnAccent", letters ? Night : dark ? Colors.Black : Colors.White);

        Of("Note.Text", letters ? NoteColor.LetterInk : dark ? NoteColor.DarkInk : NoteColor.LightInk);
        Set("Note.Dim", "#62626B", "#A0A0AA", "#6B4A2E");
        Set("Note.Mark", "#C8352B", "#FF7A6E", "#A12C1B");
        Set("Note.QuoteBar", "#B9B9C3", "#5B5B66", "#A9794E");
        Set("Note.QuoteText", "#4A4A52", "#B6B6C0", "#61401F");
        Set("Note.CodeBack", "#F4F4F6", "#17171A", "#1C6B3A14");
        Set("Note.CodeBorder", "#DEDEE4", "#38383F", "#559C7448");
        Set("Note.Rule", "#C4C4CC", "#4A4A53", "#AC8A63");
        Set("Note.Link", "#0B57B0", "#7CB7FF", "#8C2F1B");
        Set("Note.TableLine", "#B4B4BE", "#55555F", "#A9845A");
        Set("Note.Found", "#70FFC400", "#66C79A00", "#60E08A00");
        Set("Note.FoundNow", "#B0FF8A1F", "#A0E07A1A", "#88D8501A");
        Of("Note.Selection", letters ? Rgb(0x9A5A2A) : accent);
        if (letters)
        {
            app.Resources["App.Paper"] = Paper(0xF6E5C9, 0xF1DBB8, 0xE6C79C);
            Of("Note.Bar", Color.FromArgb(0x99, 0x5E, 0x35, 0x18));
        }
        else app.Resources.Remove("Note.Bar"); // the usual scroll bars

        if (page != null)
        {
            Color back = Rgb(page.Back), strip = Rgb(page.Strip), paper = Rgb(page.Paper), ink = page.Ink;
            static Color Clear(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);
            app.Resources["App.Paper"] = Paper(page.PaperLit, page.Paper, page.PaperEdge);
            Of("App.Back", back);
            Of("App.Strip", strip);
            Of("App.Tab", Rgb(page.Tab));
            Of("App.TabNow", Rgb(page.TabOn));
            Of("App.TabOn", Rgb(page.TabOn));
            Of("App.TabOnText", ink);
            Of("App.Text", ink);
            Of("App.Dim", Mix(ink, back, page.Dim));
            Of("App.Line", Mix(strip, ink, 0.10));
            Of("App.Good", Mix(Rgb(0x2C7A3F), ink, 0.40));
            Of("App.Bad", Mix(Rgb(0xB3261E), ink, 0.25));
            Of("App.Hover", Clear(ink, 0x12));
            Of("App.Pressed", Clear(ink, 0x22));
            Of("Note.Text", ink);
            Of("Note.Dim", Mix(ink, paper, page.Dim + 0.03));
            Of("Note.Mark", Mix(Rgb(0xC22F26), ink, 0.08));
            Of("Note.QuoteBar", Mix(accent, paper, 0.45));
            Of("Note.QuoteText", Mix(ink, paper, 0.20));
            Of("Note.CodeBack", Clear(accent, 0x12));
            Of("Note.CodeBorder", Clear(accent, 0x3C));
            Of("Note.Rule", Mix(accent, paper, 0.55));
            Of("Note.Link", Rgb(page.Link));
            Of("Note.TableLine", Mix(accent, paper, 0.50));
            Of("Note.Found", Color.FromArgb(0x60, 0xE0, 0x8A, 0x00));
            Of("Note.FoundNow", Color.FromArgb(0x88, 0xD8, 0x50, 0x1A));
        }
        foreach (Window w in app.Windows) Frame(w);
        Changed?.Invoke();
    }

    private static Color Mix(Color a, Color b, double part)
    {
        byte One(byte x, byte y) => (byte)Math.Round(x + (y - x) * part);
        return Color.FromRgb(One(a.R, b.R), One(a.G, b.G), One(a.B, b.B));
    }

    // Lit in the middle and a little darker around, like the paper in candle light
    private static RadialGradientBrush Paper(int lit, int middle, int edge)
    {
        var b = new RadialGradientBrush { Center = new(0.45, 0.4), GradientOrigin = new(0.45, 0.4), RadiusX = 0.85, RadiusY = 0.9 };
        b.GradientStops.Add(new(Rgb(lit), 0));
        b.GradientStops.Add(new(Rgb(middle), 0.65));
        b.GradientStops.Add(new(Rgb(edge), 1));
        b.Freeze();
        return b;
    }

    // The greys of the dark controls as wood, leather and cream. Shadows and thin dark lines stay black.
    private static Color OnWood(Color c)
    {
        if (c.R == 0 && c.A < 0xFF) return c;
        var to = c.R >= 0xF0 ? Cream : c.R < 0x20 ? Night : c.R < 0x28 ? Walnut : c.R < 0x40 ? Leather : c.R < 0x60 ? Rgb(0x6B4A2E) : Rgb(0xC5A37A);
        return Color.FromArgb(c.A, to.R, to.G, to.B);
    }

    // The greys of the light controls: black as the ink, white as it is, and what lies between in the shade of the page
    private static Color OnPaper(Color c, Page page)
    {
        if (c.R == 0) return Color.FromArgb(c.A, page.Ink.R, page.Ink.G, page.Ink.B);
        if (c.R >= 0xFD) return c;
        var back = Rgb(page.Back);
        byte Shade(byte part) => (byte)Math.Min(255, c.R * part / 0xF3);
        return Color.FromArgb(c.A, Shade(back.R), Shade(back.G), Shade(back.B));
    }

    /// <summary>
    /// Windows' own controls are drawn in greys, black, white and the accent color. This makes the same colors again in
    /// those of the theme, so that menus, lists and boxes belong to the rest.
    /// </summary>
    private static ResourceDictionary Tint(ResourceDictionary app, Color accent, Func<Color, Color> grey)
    {
        var tint = new ResourceDictionary();
        Color[] accents = [SystemColors.AccentColor, SystemColors.AccentColorLight1, SystemColors.AccentColorLight2, SystemColors.AccentColorLight3, SystemColors.AccentColorDark1, SystemColors.AccentColorDark2, SystemColors.AccentColorDark3];
        Color Tinted(Color c)
        {
            if (accents.Contains(Color.FromRgb(c.R, c.G, c.B))) return Color.FromArgb(c.A, accent.R, accent.G, accent.B);
            if (c.A == 0 || Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)) > 6) return c; // green, red and yellow say something
            return grey(c);
        }
        void Take(ResourceDictionary from)
        {
            foreach (var inner in from.MergedDictionaries) Take(inner);
            foreach (var key in from.Keys.OfType<string>().Where(k => !k.EndsWith("Style", StringComparison.Ordinal)).ToList())
                switch (from[key])
                {
                    case Color c when Tinted(c) != c: tint[key] = Tinted(c); break;
                    case SolidColorBrush b when Tinted(b.Color) != b.Color:
                        var solid = new SolidColorBrush(Tinted(b.Color)) { Opacity = b.Opacity };
                        solid.Freeze();
                        tint[key] = solid;
                        break;
                    case LinearGradientBrush g:
                        var copy = g.Clone();
                        foreach (var stop in copy.GradientStops) stop.Color = Tinted(stop.Color);
                        copy.Freeze();
                        tint[key] = copy;
                        break;
                }
        }
        foreach (var part in app.MergedDictionaries.Where(d => d.Source?.OriginalString.Contains("Fluent", StringComparison.OrdinalIgnoreCase) == true).ToList()) Take(part);
        foreach (var key in new[] { SystemColors.AccentColorBrushKey, SystemColors.AccentColorLight1BrushKey, SystemColors.AccentColorLight2BrushKey, SystemColors.AccentColorLight3BrushKey, SystemColors.HighlightBrushKey }) tint[key] = Brush(accent);
        return tint;
    }

    // Right-click menus look as Windows makes them, but never scroll
    private static void Menus(Application app)
    {
        if (app.TryFindResource("MenuTemplate") is not ControlTemplate template) return;
        var style = new Style(typeof(ContextMenu), app.TryFindResource(typeof(ContextMenu)) as Style);
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        app.Resources[typeof(ContextMenu)] = style;
    }

    /// <summary>Gives a window's title bar the theme's color, where Windows can (Windows 11).</summary>
    public static void Frame(Window w)
    {
        var handle = new WindowInteropHelper(w).Handle;
        if (handle == IntPtr.Zero) return;
        const int border = 34, caption = 35, text = 36, usual = -1;
        static int Ref(Color c) => c.R | c.G << 8 | c.B << 16;
        var (back, ink, edge) = _wanted == AppTheme.Letters ? (Ref(Night), Ref(Cream), Ref(Leather))
            : Pages.GetValueOrDefault(_wanted) is { } page ? (Ref(Rgb(page.Strip)), Ref(page.Ink), Ref(Mix(Rgb(page.Strip), page.Ink, 0.25))) : (usual, usual, usual);
        foreach (var (what, color) in new[] { (caption, back), (text, ink), (border, edge) })
        {
            int value = color;
            DwmSetWindowAttribute(handle, what, ref value, sizeof(int));
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private static Color Rgb(int c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);

    private static SolidColorBrush Brush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
