using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shell;
using Microsoft.Win32;

namespace Wisp
{
    // Colors, icons and the few controls Diglett draws itself.
    static class Look
    {
        // light, text on it, dark, text on it
        public static readonly Dictionary<string, string[]> Accents = new Dictionary<string, string[]>
        {
            ["Teal"] = new[] { "#0A6580", "#FFFFFF", "#8AD3E8", "#10252C" }, ["Blue"] = new[] { "#2559B8", "#FFFFFF", "#A5C3FF", "#0F1F3D" },
            ["Green"] = new[] { "#1D6E4B", "#FFFFFF", "#8FDDB5", "#0D2A1C" }, ["Orange"] = new[] { "#A8450F", "#FFFFFF", "#FFB68A", "#351603" },
            ["Pink"] = new[] { "#A3285F", "#FFFFFF", "#FFA9CC", "#3A0B20" }, ["Grey"] = new[] { "#46545B", "#FFFFFF", "#C3CED3", "#1A2226" },
        };
        static readonly string[] Names = { "Bar", "Page", "Field", "Soft", "Pop", "Ink", "Muted", "Line", "Hover" };
        static readonly string[] Light = { "#E1E7EA", "#FBFCFC", "#FFFFFF", "#EBF0F2", "#FFFFFF", "#1A2226", "#526068", "#1F142832", "#2678919B" };
        static readonly string[] Night = { "#161B1E", "#1F2629", "#2C3539", "#2B3438", "#262E32", "#E8EDEF", "#A3B1B8", "#1AFFFFFF", "#3878919B" };

        public static bool Dark { get; private set; }
        public static Color PageColor => Hex((Dark ? Night : Light)[1]);
        public static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);

        public static void Apply()
        {
            var t = Store.Str("theme");
            Dark = t == "Dark" || t == "Match Windows" && (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) as int?) == 0;
            var res = Application.Current.Resources;
            var set = Dark ? Night : Light;
            for (var i = 0; i < Names.Length; i++) res[Names[i]] = Paint(set[i]);
            if (!Accents.TryGetValue(Store.Str("accent"), out var a)) a = Accents["Teal"];
            res["Accent"] = Paint(a[Dark ? 2 : 0]); res["OnAccent"] = Paint(a[Dark ? 3 : 1]);
        }
        static SolidColorBrush Paint(string hex) { var b = new SolidColorBrush(Hex(hex)); b.Freeze(); return b; }

        public static void Styles()
        {
            const string ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
            var d = (ResourceDictionary)XamlReader.Parse($@"<ResourceDictionary {ns}>
 <Style x:Key='Flat' TargetType='Button'>
  <Setter Property='Background' Value='Transparent'/><Setter Property='Foreground' Value='{{DynamicResource Ink}}'/>
  <Setter Property='FocusVisualStyle' Value='{{x:Null}}'/><Setter Property='HorizontalContentAlignment' Value='Center'/><Setter Property='VerticalContentAlignment' Value='Center'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
   <Border CornerRadius='9' Background='{{TemplateBinding Background}}'><Border x:Name='h' CornerRadius='9' BorderThickness='2' BorderBrush='Transparent' Padding='{{TemplateBinding Padding}}'>
    <ContentPresenter HorizontalAlignment='{{TemplateBinding HorizontalContentAlignment}}' VerticalAlignment='{{TemplateBinding VerticalContentAlignment}}'/></Border></Border>
   <ControlTemplate.Triggers>
    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Background' Value='{{DynamicResource Hover}}'/></Trigger>
    <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='h' Property='BorderBrush' Value='{{DynamicResource Accent}}'/></Trigger>
    <Trigger Property='IsEnabled' Value='False'><Setter TargetName='h' Property='Opacity' Value='.35'/></Trigger>
   </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style x:Key='Caption' TargetType='Button' BasedOn='{{StaticResource Flat}}'>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='h' Background='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
   <ControlTemplate.Triggers><MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/><Condition Property='Tag' Value='close'/></MultiTrigger.Conditions><Setter TargetName='h' Property='Background' Value='#C42B1C'/><Setter Property='Foreground' Value='White'/></MultiTrigger>
   <MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/><Condition Property='Tag' Value='{{x:Null}}'/></MultiTrigger.Conditions><Setter TargetName='h' Property='Background' Value='{{DynamicResource Hover}}'/></MultiTrigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style x:Key='Plain' TargetType='TextBox'>
  <Setter Property='Background' Value='Transparent'/><Setter Property='Foreground' Value='{{DynamicResource Ink}}'/><Setter Property='CaretBrush' Value='{{DynamicResource Ink}}'/>
  <Setter Property='SelectionBrush' Value='{{DynamicResource Accent}}'/><Setter Property='BorderThickness' Value='0'/><Setter Property='VerticalContentAlignment' Value='Center'/><Setter Property='FocusVisualStyle' Value='{{x:Null}}'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center' Background='Transparent'/></ControlTemplate></Setter.Value></Setter>
 </Style>
</ResourceDictionary>");
            Application.Current.Resources.MergedDictionaries.Add(d);
        }

        public static class Icons
        {
            public const string Back = "M11 4 6 9l5 5", Forward = "M7 4l5 5-5 5", Reload = "M14.5 9a5.5 5.5 0 1 1-1.7-4M14.5 2.8v3h-3", Stop = "M4.5 4.5l9 9M13.5 4.5l-9 9",
                Home = "M3 8.2 9 3l6 5.2V15H3z", Plus = "M9 3.5v11M3.5 9h11", Menu = "M3 6h12M3 12h12", Close = "M2.5 2.5l7 7M9.5 2.5l-7 7",
                Star = "M9 2.6l1.95 3.95 4.35.63-3.15 3.07.74 4.34L9 12.54l-3.89 2.05.74-4.34L2.7 7.18l4.35-.63z",
                Key = "M12 3a3.4 3.4 0 1 0 0 6.8 3.4 3.4 0 0 0 0-6.8M9.5 8.9 3.6 14.8M5.6 12.8l1.9 1.9", Down = "M9 3v8.5M5.5 8.2 9 11.7l3.5-3.5M3.5 15h11", Puzzle = "M7 4.6a1.6 1.6 0 1 1 3.2 0V5.4H13V8.2h.8a1.6 1.6 0 1 1 0 3.2H13V14.6H4V11.4h.9a1.6 1.6 0 1 0 0-3.2H4V5.4H7z",
                Min = "M.5 5.5h10", Max = "M1 1h9v9H1z", Restore = "M1 3h7v7H1zM3 3V1h7v7H8", X = "M1 1l9 9M10 1l-9 9", Sound = "M3 7v4h2.5L9 14V4L5.5 7zM11.5 6.8a3 3 0 0 1 0 4.4M13.3 5a5.6 5.6 0 0 1 0 8", Mute = "M3 7v4h2.5L9 14V4L5.5 7zM12 7l3.5 4M15.5 7 12 11";
        }

        public static FrameworkElement Icon(string data, double size = 18, FrameworkElement owner = null, double box = 18)
        {
            var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(data), StrokeThickness = box > 12 ? 1.6 : box > 11 ? 1.5 : 1, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            p.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = System.Windows.Data.RelativeSource.Self });
            return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = box, Height = box, Children = { p } } };
        }

        public static T Res<T>(this T el, DependencyProperty p, string key) where T : FrameworkElement { el.SetResourceReference(p, key); return el; }

        public static Button Button(object content, string name, Action click, double w = 36, double h = 36, string style = "Flat")
        {
            var b = new Button { Content = content, Width = w, Height = h, ToolTip = name, Focusable = true };
            b.SetResourceReference(FrameworkElement.StyleProperty, style);
            AutomationProperties.SetName(b, name ?? "");
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.Click += (s, e) => { b.Focus(); click(); };
            return b;
        }

        public static TextBlock Text(string s, double size = 14, string color = "Ink", FontWeight? weight = null)
            => new TextBlock { Text = s, FontSize = size, FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }.Res(TextBlock.ForegroundProperty, color);

        // A floating card under a button
        public static Popup Card(FrameworkElement target, UIElement content, double width, bool right = true)
        {
            var card = new Border { Width = width, Margin = new Thickness(16, 6, 16, 26), Padding = new Thickness(8), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Child = content, Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Direction = 270, Opacity = .28, Color = Hex("#0A141A") } }
                .Res(Border.BackgroundProperty, "Pop").Res(Border.BorderBrushProperty, "Line");
            var p = new Popup { AllowsTransparency = true, StaysOpen = false, PlacementTarget = target, Placement = PlacementMode.Custom, Child = card, PopupAnimation = Store.On("motion") ? PopupAnimation.Fade : PopupAnimation.None };
            TextElement.SetFontFamily(card, App.Font); TextElement.SetFontSize(card, 14);
            p.CustomPopupPlacementCallback = (pop, tgt, off) => new[] { new CustomPopupPlacement(new Point(right ? tgt.Width - pop.Width + 16 * pop.Width / (width + 32) : -16 * pop.Width / (width + 32), tgt.Height), PopupPrimaryAxis.Horizontal) };
            return p;
        }

        public static Button Row(string name, string note, Action click)
        {
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(Text(name)); var n = Text(note, 13, "Muted"); n.Margin = new Thickness(16, 0, 0, 0); Grid.SetColumn(n, 1); g.Children.Add(n);
            var b = Button(g, null, click, double.NaN, 40); AutomationProperties.SetName(b, name);
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(10, 0, 10, 0); return b;
        }

        public static Button Switch(string name, bool on, Action<bool> flip)
        {
            var knob = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(3) };
            if (on) knob.SetResourceReference(Border.BackgroundProperty, "OnAccent"); else knob.Background = Brushes.White;
            var track = new Border { Width = 38, Height = 22, CornerRadius = new CornerRadius(11), Child = knob };
            if (on) track.SetResourceReference(Border.BackgroundProperty, "Accent"); else track.Background = new SolidColorBrush(Hex(Dark ? "#55646C" : "#7C8E97"));
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(Text(name)); Grid.SetColumn(track, 1); g.Children.Add(track);
            var b = Button(g, null, () => flip(!on), double.NaN, 44); AutomationProperties.SetName(b, name + (on ? ", on" : ", off"));
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(10, 0, 10, 0); return b;
        }

        public static Border Choice(string[] names, string current, Action<string> pick)
        {
            var g = new Grid();
            foreach (var n in names)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(n.Length + 5, GridUnitType.Star) });
                var on = n == current; var b = Button(Text(n, 14, on ? "OnAccent" : "Ink"), null, () => pick(n), double.NaN, 34);
                AutomationProperties.SetName(b, n); if (on) b.SetResourceReference(Control.BackgroundProperty, "Accent");
                Grid.SetColumn(b, g.ColumnDefinitions.Count - 1); g.Children.Add(b);
            }
            return new Border { Child = g, CornerRadius = new CornerRadius(11), Padding = new Thickness(3), Margin = new Thickness(4, 4, 4, 0) }.Res(Border.BackgroundProperty, "Soft");
        }

        public static string AskText(Window owner, string title, string value, string yes) { var box = new TextBox { Text = value, FontSize = 14 }; return Ask(owner, title, null, yes, "Cancel", box) ? box.Text : null; }
        public static Tuple<string, string> AskTwo(Window owner, string title, string first, string a, string second, string b, string yes)
        {
            TextBox x = new TextBox { Text = a, FontSize = 14 }, y = new TextBox { Text = b, FontSize = 14 }; var s = new StackPanel { Margin = new Thickness(0, 4, 0, 20) };
            foreach (var p in new[] { Tuple.Create(first, x), Tuple.Create(second, y) }) { var l = Text(p.Item1, 13, "Muted"); l.Margin = new Thickness(2, 10, 0, 6); s.Children.Add(l); p.Item2.SetResourceReference(FrameworkElement.StyleProperty, "Plain"); AutomationProperties.SetName(p.Item2, p.Item1); s.Children.Add(new Border { Height = 42, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 0, 12, 0), Child = p.Item2 }.Res(Border.BackgroundProperty, "Soft")); }
            return Ask(owner, title, null, yes, "Cancel", x, s) ? Tuple.Create(x.Text, y.Text) : null;
        }
        public static bool Ask(Window owner, string title, string text, string yes, string no = "Cancel", TextBox box = null, UIElement fields = null)
        {
            var w = new Window { Owner = owner, Title = title, Width = 420, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, AllowsTransparency = true, Background = Brushes.Transparent, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = App.Font };
            var body = new StackPanel { Margin = new Thickness(22) };
            var h = Text(title, 18, "Ink", FontWeights.SemiBold); h.TextWrapping = TextWrapping.Wrap; body.Children.Add(h);
            var p = Text(text ?? "", 14, "Muted"); p.TextWrapping = TextWrapping.Wrap; p.LineHeight = 21; p.Margin = new Thickness(0, 10, 0, 20); if (fields != null) body.Children.Add(fields); else if (box == null) body.Children.Add(p); else { box.SetResourceReference(FrameworkElement.StyleProperty, "Plain"); body.Children.Add(new Border { Height = 42, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 14, 0, 20), Child = box }.Res(Border.BackgroundProperty, "Soft")); }
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var ok = Button(Text(yes, 14, "OnAccent"), null, () => w.DialogResult = true, double.NaN, 40); ok.Padding = new Thickness(18, 0, 18, 0); ok.SetResourceReference(Control.BackgroundProperty, "Accent"); ok.IsDefault = true; ok.Margin = new Thickness(8, 0, 0, 0);
            if (no != null) { var c = Button(Text(no), null, () => w.DialogResult = false, double.NaN, 40); c.Padding = new Thickness(18, 0, 18, 0); c.IsCancel = true; c.SetResourceReference(Control.BackgroundProperty, "Soft"); row.Children.Add(c); }
            row.Children.Add(ok); body.Children.Add(row);
            w.Content = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Child = body }.Res(Border.BackgroundProperty, "Pop").Res(Border.BorderBrushProperty, "Line");
            if (box != null) w.Loaded += (s, e) => { box.Focus(); box.SelectAll(); };
            return w.ShowDialog() == true;
        }
    }
}
