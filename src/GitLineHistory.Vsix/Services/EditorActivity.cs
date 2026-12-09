using System;
using System.Windows.Threading;
using GitLineHistory.Vsix.Editor;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text.Editor;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>One debounced signal for "the caret, selection, focused document or its blame changed".</summary>
    internal static class EditorActivity
    {
        private static DispatcherTimer? _timer;

        /// <summary>Raised on the UI thread, at most every 300 ms.</summary>
        public static event EventHandler? Changed;

        /// <summary>The document view that last had focus (null once it closes).</summary>
        public static IWpfTextView? LastView { get; private set; }

        public static void Attach(IWpfTextView view, DocumentBlameTracker tracker)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            void OnCaret(object? s, CaretPositionChangedEventArgs e) => Notify(view, false);
            void OnSelection(object? s, EventArgs e) => Notify(view, false);
            void OnFocus(object? s, EventArgs e) => Notify(view, true);
            void OnBlame(object? s, EventArgs e) { if (LastView == view) Notify(view, false); }

            view.Caret.PositionChanged += OnCaret;
            view.Selection.SelectionChanged += OnSelection;
            view.GotAggregateFocus += OnFocus;
            tracker.BlameChanged += OnBlame;
            view.Closed += (_, _) =>
            {
                view.Caret.PositionChanged -= OnCaret;
                view.Selection.SelectionChanged -= OnSelection;
                view.GotAggregateFocus -= OnFocus;
                tracker.BlameChanged -= OnBlame;
                if (LastView == view)
                {
                    LastView = null;
                    Restart();
                }
            };
            if (view.HasAggregateFocus || LastView == null) Notify(view, true);
        }

        private static void Notify(IWpfTextView view, bool focused)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!focused && !view.HasAggregateFocus && LastView != view) return;
            LastView = view;
            Restart();
        }

        private static void Restart()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
                _timer.Tick += (_, _) =>
                {
                    _timer.Stop();
                    Changed?.Invoke(null, EventArgs.Empty);
                };
            }
            _timer.Stop();
            _timer.Start();
        }
    }
}
