using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.History;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>Small helpers so the code-built windows share one Visual Studio 2026-style look (see Theme.xaml).</summary>
    internal static class Ui
    {
        public static readonly FontFamily Mono = new FontFamily("Cascadia Mono, Consolas");

        private static readonly Uri ThemeUri = new Uri("/GitLineHistory.Vsix;component/UI/Theme.xaml", UriKind.Relative);

        /// <summary>VS theme, environment font and our shared styles for a window's root control.</summary>
        public static void ThemeRoot(Control root)
        {
            Themes.SetUseVsTheme(root, true);
            root.SetResourceReference(Control.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            root.SetResourceReference(Control.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            root.SetResourceReference(Control.FontFamilyProperty, VsFonts.EnvironmentFontFamilyKey);
            root.SetResourceReference(Control.FontSizeProperty, VsFonts.EnvironmentFontSizeKey);
            try
            {
                root.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(ThemeUri));
            }
            catch (Exception e)
            {
                // Without the styles the window still works with plain controls.
                e.Log();
            }
        }

        public static void ThemeList(Control list)
        {
            list.BorderThickness = new Thickness(0);
            list.SetResourceReference(Control.BackgroundProperty, TreeViewColors.BackgroundBrushKey);
            list.SetResourceReference(Control.ForegroundProperty, TreeViewColors.BackgroundTextBrushKey);
        }

        /// <summary>The usual window layout: toolbar strip across the top, padded content below.</summary>
        public static DockPanel Frame(UIElement toolbar, UIElement content, params UIElement[] headers)
        {
            var dock = new DockPanel();
            var bar = new Border { Child = toolbar };
            bar.SetResourceReference(FrameworkElement.StyleProperty, "Glh.Toolbar");
            DockPanel.SetDock(bar, Dock.Top);
            dock.Children.Add(bar);
            foreach (var header in headers)
            {
                if (header is FrameworkElement fe && fe.Margin == default) fe.Margin = new Thickness(10, 6, 10, 0);
                DockPanel.SetDock(header, Dock.Top);
                dock.Children.Add(header);
            }
            if (content is FrameworkElement body && body.Margin == default) body.Margin = new Thickness(4, 6, 4, 4);
            dock.Children.Add(content);
            return dock;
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
            var link = new Hyperlink(new Run(text)) { TextDecorations = null };
            link.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
            link.MouseEnter += (_, _) => link.TextDecorations = TextDecorations.Underline;
            link.MouseLeave += (_, _) => link.TextDecorations = null;
            link.Click += (_, _) =>
            {
                try { onClick(); }
                catch (Exception e) { e.Log(); }
            };
            return new TextBlock(link) { Margin = new Thickness(0, 0, 14, 0), Cursor = Cursors.Hand, ToolTip = tooltip, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>Flat toolbar button with text.</summary>
        public static Button Button(string text, Action onClick, string? tooltip = null)
        {
            var b = new Button { Content = text, ToolTip = tooltip, Padding = new Thickness(8, 2, 8, 2) };
            Style(b);
            b.Click += (_, _) => Run(onClick);
            return b;
        }

        /// <summary>Flat toolbar button with a VS icon; the tooltip is its name.</summary>
        public static Button IconButton(ImageMoniker icon, string tooltip, Action onClick)
        {
            var b = new Button { Content = Icon(icon), ToolTip = tooltip };
            AutomationName(b, tooltip);
            Style(b);
            b.Click += (_, _) => Run(onClick);
            return b;
        }

        /// <summary>Flat toggle with text (shown pressed while on).</summary>
        public static ToggleButton Toggle(string text, bool isChecked, Action<bool> changed, string tooltip)
        {
            var t = new ToggleButton { Content = text, IsChecked = isChecked, ToolTip = tooltip, Padding = new Thickness(8, 2, 8, 2) };
            Style(t);
            t.Checked += (_, _) => changed(true);
            t.Unchecked += (_, _) => changed(false);
            return t;
        }

        /// <summary>Flat toggle with a VS icon (shown pressed while on).</summary>
        public static ToggleButton IconToggle(ImageMoniker icon, bool isChecked, Action<bool> changed, string tooltip)
        {
            var t = new ToggleButton { Content = Icon(icon), IsChecked = isChecked, ToolTip = tooltip };
            AutomationName(t, tooltip);
            Style(t);
            t.Checked += (_, _) => changed(true);
            t.Unchecked += (_, _) => changed(false);
            return t;
        }

        /// <summary>"Follow the editor" and "Pin" toggles shared by the windows that track the editor.</summary>
        public static (ToggleButton Follow, ToggleButton Pin) FollowAndPin(string followTip, string pinTip, Action refresh)
        {
            var follow = IconToggle(KnownMonikers.SyncContent, true, on => { if (on) refresh(); }, followTip);
            var pin = IconToggle(KnownMonikers.Pin, false, on => { if (!on) refresh(); }, pinTip);
            return (follow, pin);
        }

        public static FrameworkElement ToolbarSeparator()
        {
            var line = new Border { Width = 1, Height = 16, Margin = new Thickness(4, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            line.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.CommandBarToolBarSeparatorBrushKey);
            return line;
        }

        /// <summary>Search box with a magnifier and a placeholder; Esc clears it.</summary>
        public static TextBox SearchBox(string placeholder, double width)
        {
            var box = new TextBox { Width = width, Margin = new Thickness(0, 0, 6, 0), Tag = placeholder, ToolTip = placeholder };
            box.SetResourceReference(FrameworkElement.StyleProperty, "Glh.SearchBox");
            AutomationName(box, placeholder);
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape || box.Text.Length == 0) return;
                box.Clear();
                e.Handled = true;
            };
            return box;
        }

        /// <summary>Toolbar row; items dock left. Pass <paramref name="fill"/> to stretch one item (a search box) over the rest.</summary>
        public static DockPanel Toolbar(params UIElement[] items) => ToolbarWithFill(null, items);

        public static DockPanel ToolbarWithFill(UIElement? fill, params UIElement[] items)
        {
            var bar = new DockPanel { LastChildFill = fill != null };
            foreach (var item in items)
            {
                DockPanel.SetDock(item, Dock.Left);
                bar.Children.Add(item);
            }
            if (fill != null)
            {
                if (fill is FrameworkElement fe)
                {
                    fe.Width = double.NaN;
                    fe.MinWidth = 120;
                    fe.Margin = new Thickness(6, 0, 0, 0);
                }
                bar.Children.Add(fill);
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

        public static string KindName(ChangeKind k) => k switch
        {
            ChangeKind.Added => "Added",
            ChangeKind.Deleted => "Deleted",
            ChangeKind.Renamed => "Renamed",
            ChangeKind.Copied => "Copied",
            ChangeKind.TypeChanged => "Type changed",
            ChangeKind.Untracked => "Untracked",
            _ => "Modified",
        };

        /// <summary>A changed-file row: file icon, name, dimmed folder, status letter and line counts.</summary>
        public static ListBoxItem FileItem(ChangedFile f) => new ListBoxItem { Content = new FileNode(f, null, indent: false), Tag = f };

        private static readonly Dictionary<string, ImageMoniker> FileIcons = new Dictionary<string, ImageMoniker>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The icon Solution Explorer uses for this kind of file.</summary>
        public static ImageMoniker FileIcon(string path)
        {
            var ext = Path.GetExtension(path) ?? "";
            if (FileIcons.TryGetValue(ext, out var cached)) return cached;
            var moniker = KnownMonikers.Document;
            try
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (Package.GetGlobalService(typeof(SVsImageService)) is IVsImageService2 images)
                {
                    var found = images.GetImageMonikerForFile(Path.GetFileName(path));
                    if (found.Guid != Guid.Empty) moniker = found;
                }
            }
            catch (Exception e)
            {
                e.Log();
            }
            FileIcons[ext] = moniker;
            return moniker;
        }

        private static CrispImage Icon(ImageMoniker moniker) => new CrispImage { Moniker = moniker, Width = 16, Height = 16 };

        private static void Style(ButtonBase b) => b.SetResourceReference(FrameworkElement.StyleProperty, "Glh.ToolButton");

        private static void AutomationName(DependencyObject d, string name) => System.Windows.Automation.AutomationProperties.SetName(d, name);

        private static void Run(Action action)
        {
            try { action(); }
            catch (Exception e) { e.Log(); }
        }
    }
}
