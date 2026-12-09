using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.History;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>Small helpers so the code-built windows share one themed look.</summary>
    internal static class Ui
    {
        public static readonly FontFamily Mono = new FontFamily("Consolas");

        public static void ThemeRoot(Control root)
        {
            Themes.SetUseVsTheme(root, true);
            root.SetResourceReference(Control.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            root.SetResourceReference(Control.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
        }

        public static void ThemeList(Control list)
        {
            list.BorderThickness = new Thickness(0);
            list.SetResourceReference(Control.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            list.SetResourceReference(Control.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
        }

        public static TextBlock Text(string text, bool bold = false, bool muted = false, double bottom = 0)
        {
            var t = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, bottom), VerticalAlignment = VerticalAlignment.Center };
            if (bold) t.FontWeight = FontWeights.SemiBold;
            if (muted) t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.SystemGrayTextBrushKey);
            return t;
        }

        public static TextBlock Link(string text, Action onClick, string? tooltip = null)
        {
            var link = new Hyperlink(new Run(text));
            link.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
            link.Click += (_, _) =>
            {
                try { onClick(); }
                catch (Exception e) { e.Log(); }
            };
            return new TextBlock(link) { Margin = new Thickness(0, 0, 12, 0), Cursor = Cursors.Hand, ToolTip = tooltip, VerticalAlignment = VerticalAlignment.Center };
        }

        public static Button Button(string text, Action onClick, string? tooltip = null)
        {
            var b = new Button { Content = text, ToolTip = tooltip, Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            b.Click += (_, _) =>
            {
                try { onClick(); }
                catch (Exception e) { e.Log(); }
            };
            return b;
        }

        public static ToggleButton Toggle(string text, bool isChecked, Action<bool> changed, string tooltip)
        {
            var t = new ToggleButton { Content = text, IsChecked = isChecked, ToolTip = tooltip, Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            t.Checked += (_, _) => changed(true);
            t.Unchecked += (_, _) => changed(false);
            return t;
        }

        public static TextBox SearchBox(string placeholder, double width)
        {
            var box = new TextBox { Width = width, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = placeholder };
            return box;
        }

        public static DockPanel Toolbar(params UIElement[] items)
        {
            var bar = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var item in items)
            {
                DockPanel.SetDock(item, Dock.Left);
                bar.Children.Add(item);
            }
            return bar;
        }

        public static string KindLetter(ChangeKind k) => k switch
        {
            ChangeKind.Added => "A",
            ChangeKind.Deleted => "D",
            ChangeKind.Renamed => "R",
            ChangeKind.Copied => "C",
            ChangeKind.TypeChanged => "T",
            ChangeKind.Untracked => "U",
            _ => "M",
        };

        /// <summary>"M  src/a.cs   +3 −1" for a changed-file list.</summary>
        public static ListBoxItem FileItem(ChangedFile f)
        {
            var counts = f.Kind == ChangeKind.Untracked ? "new" : f.Added == null ? (f.Kind == ChangeKind.Deleted || f.Kind == ChangeKind.Added ? "" : "binary") : $"+{f.Added} −{f.Deleted}";
            var path = f.OldPath != null ? $"{f.OldPath} → {f.Path}" : f.Path;
            return new ListBoxItem { Content = $"{KindLetter(f.Kind)}  {path}   {counts}", Tag = f, ToolTip = path };
        }
    }
}
