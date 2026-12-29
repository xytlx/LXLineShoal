using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shoal
{
    // Lightweight row projections. WPF creates controls for visible rows only.
    public sealed class Row
    {
        public Match Hit { get; private set; }
        public string Name { get { return Hit.Source.Name; } }
        public string Full { get { return Hit.Source.Path; } }
        public string Folder { get { return Hit.Source.Folder; } }
        public string Number { get; private set; }
        public int Line { get { return Hit.Line; } }
        public string AboveNo { get { return Hit.Before == null ? "" : (Line - 1).ToString(); } }
        public string BelowNo { get { return Hit.After == null ? "" : (Line + 1).ToString(); } }
        public string Above { get { return Short(Hit.Before); } }
        public string Below { get { return Short(Hit.After); } }
        public string Left { get; private set; }
        public string Term { get; private set; }
        public string Right { get; private set; }
        static string Short(string text)
        {
            return text == null || text.Length <= 220 ? text : text.Substring(0, 220) + "…";
        }
        public Row(Match item, string query, string number)
        {
            Hit = item;
            Number = number;
            int start = Math.Max(0, item.Column - 18);
            Left = (start == 0 ? "" : "…") + item.Text.Substring(start, item.Column - start);
            Term = item.Text.Substring(item.Column, query.Length);
            int end = item.Column + query.Length;
            Right = item.Text.Substring(end, Math.Min(220, item.Text.Length - end));
        }
        public override string ToString() { return Full + " " + Number + " " + Left + Term + Right; }
    }

    public sealed class Workspace
    {
        readonly string preference;
        readonly List<Source> files = new List<Source>();
        readonly ListBox sources, results;
        readonly TextBox query;
        readonly CheckBox exact;
        string[] pending;
        string panel, notice;
        int rejected, current;
        bool painting, writing;
        CancellationTokenSource cancel;
        IInputElement returnFocus;
        public Grid Root { get; private set; }
        public bool Chinese { get; private set; }
        public Scan Result { get; private set; }
        public bool Busy { get { return cancel != null; } }
        Source Selected { get { return sources.SelectedIndex < 0 ? null : files[sources.SelectedIndex]; } }
        FrameworkElement Find(string name) { return (FrameworkElement)Root.FindName(name); }
        Button B(string name) { return (Button)Find(name); }
        TextBlock T(string name) { return (TextBlock)Find(name); }
        string L(string key, params object[] args) { return String.Format(Labels.Get(key, Chinese), args); }
        void Show(string name, bool visible) { Find(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed; }
        Brush Color(string key) { return (Brush)Root.Resources[key]; }
        static Brush Paint(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
        static Stream Resource(string name) { return typeof(Workspace).Assembly.GetManifestResourceStream(name); }
        public static BitmapFrame Icon()
        {
            using (var stream = Resource("app.ico"))
                return BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }

        public Workspace(string pref)
        {
            preference = pref;
            try { Chinese = File.ReadAllText(pref) == "zh-CN"; }
            catch { Chinese = false; }
            using (var stream = Resource("View.xaml")) Root = (Grid)XamlReader.Load(stream);
            using (var stream = Resource("app.ico"))
            {
                var images = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                ((Image)Find("Logo")).Source = images.Frames.Last();
            }
            sources = (ListBox)Find("Sources");
            results = (ListBox)Find("Results");
            query = (TextBox)Find("Query");
            exact = (CheckBox)Find("Exact");
            B("En").Click += delegate { SetLanguage(false); };
            B("Zh").Click += delegate { SetLanguage(true); };
            B("Go").Click += delegate { if (Busy) Cancel(); else Search(); };
            B("AddFiles").Click += delegate { Choose(false); };
            B("Start").Click += delegate {
                if (files.Count == 0) Choose(false);
                else { query.Focus(); query.SelectAll(); }
            };
            B("Open").Click += delegate { Choose(true); };
            B("Save").Click += delegate { Save(false); };
            B("Export").Click += delegate { Save(true); };
            B("Help").Click += delegate { Modal("help"); };
            Root.SizeChanged += delegate {
                Find("Artwork").Height = Root.ActualHeight < 620 ? 55 : 134;
                Find("Empty").Margin = new Thickness(12, 0, 12, Root.ActualHeight < 620 ? 3 : 24);
                Show("Artwork", files.Count == 0 && Root.ActualHeight >= 540);
            };
            B("FileInfo").Click += delegate { if (Selected != null) Modal("file"); };
            B("Detail").Click += delegate { Detail(); };
            B("Back").Click += delegate { ClosePanel(); };
            B("Confirm").Click += delegate { Accept(); };
            B("All").Click += delegate { sources.SelectedIndex = -1; };
            B("Remove").Click += delegate { Remove(); };
            B("Clear").Click += delegate { Modal("clear"); };
            sources.SelectionChanged += delegate { if (!painting) { RebuildRows(false); State(); } };
            results.SelectionChanged += delegate { B("Detail").IsEnabled = results.SelectedIndex >= 0; };
            results.MouseDoubleClick += delegate { Detail(); };
            query.TextChanged += delegate { Changed(); };
            exact.Checked += delegate { Changed(); };
            exact.Unchecked += delegate { Changed(); };
            Root.PreviewKeyDown += KeyDown;
            Root.PreviewDragOver += delegate(object s, DragEventArgs e) {
                e.Effects = CanDrop(e) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            Root.PreviewDrop += delegate(object s, DragEventArgs e) {
                if (CanDrop(e)) Add((string[])e.Data.GetData(DataFormats.FileDrop));
                e.Handled = true;
            };
            SetLabels();
            Refresh(false);
        }

        bool CanDrop(DragEventArgs e)
        {
            return panel == null && !Busy && !writing && e.Data.GetDataPresent(DataFormats.FileDrop);
        }

        void KeyDown(object sender, KeyEventArgs e)
        {
            if (panel != null)
            {
                if (e.Key == Key.Escape) { ClosePanel(); e.Handled = true; }
                return;
            }
            if (e.Key == Key.Escape && Busy) Cancel();
            else if (writing) return;
            else if (e.Key == Key.F1) Modal("help");
            else if (Busy) return;
            else if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.F) { query.Focus(); query.SelectAll(); }
                else if (e.Key == Key.O) Choose(true);
                else if (e.Key == Key.N) Choose(false);
                else if (e.Key == Key.S && files.Count > 0) Save(false);
                else return;
            }
            else if (e.Key == Key.Return && query.IsKeyboardFocusWithin) Search();
            else if (e.Key == Key.Return && results.IsKeyboardFocusWithin) Detail();
            else if (e.Key == Key.Delete && sources.IsKeyboardFocusWithin) Remove();
            else return;
            e.Handled = true;
        }

        void SetLabels()
        {
            Root.Language = XmlLanguage.GetLanguage(Chinese ? "zh-CN" : "en-US");
            foreach (var id in new[] { "Open","Save","Help","AddFiles","All","FileInfo","Remove","Clear","Export","Detail" })
                B(id).Content = L(id);
            foreach (var id in new[] { "ScopeTitle","DropTitle","DropText","Prompt","Keys" })
                T(id).Text = L(id);
            foreach (string key in new[] { "En", "Zh" })
            {
                bool on = (key == "Zh") == Chinese;
                B(key).Background = on ? Paint("#3A416C") : Brushes.Transparent;
                B(key).Foreground = on ? Brushes.White : Color("muted");
                AutomationProperties.SetName(B(key), B(key).Content.ToString());
            }
            exact.Content = L("Exact");
            query.ToolTip = L("queryTip");
            B("Save").ToolTip = L("saveTitle");
            B("Export").ToolTip = L("exportTip");
            B("All").ToolTip = L("useAll");
            B("Detail").ToolTip = L("detailTip");
            AutomationProperties.SetName(query, L("Prompt"));
            AutomationProperties.SetName(sources, L("ScopeTitle"));
            AutomationProperties.SetName(results, L("Summary"));
            AutomationProperties.SetName(Find("Progress"), L("running"));
        }

        void SetLanguage(bool zh)
        {
            Chinese = zh;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(preference));
                File.WriteAllText(preference, zh ? "zh-CN" : "en");
            }
            catch { notice = "session"; }
            SetLabels();
            Refresh(true);
        }

        public void Add(string[] paths)
        {
            if (Busy || writing || panel != null) return;
            rejected = 0;
            int before = files.Count;
            foreach (var path in paths)
            {
                if (files.Count == Engine.MaxFiles || files.Any(f => String.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)))
                { rejected++; continue; }
                try { Engine.Validate(path); }
                catch (InvalidDataException) { rejected++; continue; }
                files.Add(new Source(path) { Code = Engine.Inspect(path) });
            }
            notice = rejected > 0 ? "addWarn" : null;
            if (files.Count != before)
            {
                ResetResults();
                Refresh(false);
                query.Focus();
            }
            else State();
        }

        void Remove()
        {
            if (Selected == null || Busy || writing) return;
            files.RemoveAt(sources.SelectedIndex);
            ResetResults();
            notice = null;
            Refresh(false);
        }

        void ResetResults()
        {
            if (Result != null)
            {
                for (int i = 0; i < files.Count; i++)
                    files[i] = new Source(files[i].Path) { Code = files[i].Code == "missing" ? "missing" : "ready" };
            }
            Result = null;
        }

        void Changed()
        {
            notice = null;
            if (Result != null) { ResetResults(); Refresh(true); }
            else State();
        }

        string[] Paths() { return files.Select(f => f.Path).ToArray(); }

        void Choose(bool scope)
        {
            try
            {
                var picker = new OpenFileDialog {
                    Title = L(scope ? "Open" : "AddFiles"), Multiselect = !scope,
                    Filter = scope ? L("scopeType") + "|*.shoal" : L("any") + "|*.*",
                    CheckFileExists = true, DereferenceLinks = false, RestoreDirectory = true
                };
                if (picker.ShowDialog() != true) return;
                if (scope) Review(picker.FileName);
                else Add(picker.FileNames);
            }
            catch { notice = "invalid"; State(); }
        }

        public void Review(string path)
        {
            if (Busy || writing || panel != null) return;
            try { pending = Engine.ReadScope(path); Modal("review"); }
            catch { pending = null; notice = "invalid"; State(); }
        }

        async void Save(bool report)
        {
            if (Busy || writing || files.Count == 0 || (report && Result == null)) return;
            try
            {
                var picker = new SaveFileDialog {
                    Title = L(report ? "exportTitle" : "saveTitle"), AddExtension = true,
                    Filter = report ? L("textType") + "|*.txt" : L("scopeType") + "|*.shoal",
                    FileName = report ? "matches.txt" : "search.shoal",
                    OverwritePrompt = true, RestoreDirectory = true, DereferenceLinks = false
                };
                if (picker.ShowDialog() != true) return;
                string path = picker.FileName;
                if (report)
                {
                    writing = true;
                    bool language = Chinese;
                    notice = "busySave";
                    State();
                    var snapshot = Result;
                    await Task.Run(() => Engine.Export(path, snapshot, language));
                }
                else Engine.SaveScope(path, Paths());
                notice = report ? "exported" : "saved";
            }
            catch { notice = "writeError"; }
            finally { writing = false; State(); }
        }

        void Search()
        {
            if (files.Count == 0) { notice = "noAdd"; State(); return; }
            if (query.Text.Length == 0 || Busy || writing || panel != null) return;
            string[] input = Paths();
            string term = query.Text;
            bool matchCase = exact.IsChecked == true;
            cancel = new CancellationTokenSource();
            var token = cancel.Token;
            notice = null;
            current = 0;
            ResetResults();
            Refresh(false);
            var work = Task.Run(() => Engine.Search(input, term, matchCase, token, i => {
                Root.Dispatcher.BeginInvoke(new Action(() => {
                    if (Busy && cancel.Token == token) { current = i; Progress(); }
                }));
            }), token);
            work.ContinueWith(t => Root.Dispatcher.BeginInvoke(new Action(() => {
                if (t.IsFaulted) { var ignored = t.Exception; notice = "scanError"; }
                else if (t.IsCanceled || token.IsCancellationRequested) notice = "cancelled";
                else
                {
                    Result = t.Result;
                    files.Clear();
                    files.AddRange(Result.Files);
                }
                cancel.Dispose();
                cancel = null;
                Refresh(false);
                if (panel == null) query.Focus();
            })));
        }

        public void Cancel() { if (Busy) cancel.Cancel(); }

        void Progress()
        {
            var progress = (ProgressBar)Find("Progress");
            progress.Maximum = files.Count;
            progress.Value = current;
            T("Status").Text = L("progress", current + 1, files.Count);
        }

        void Modal(string kind)
        {
            panel = kind;
            string title, hint, body;
            if (kind == "review")
            {
                title = L("review"); hint = L("reviewHint"); body = String.Join("\r\n\r\n", pending);
            }
            else if (kind == "clear")
            {
                title = L("confirmClear"); hint = L("clearHint"); body = String.Join("\r\n", Paths());
            }
            else if (kind == "file")
            {
                title = L("FileInfo"); hint = L("displayHint");
                var item = Selected;
                body = item.Path + "\r\n\r\n" + L(item.Code);
                if (item.Code == "ok") body += "   ·   " + item.Charset + "   ·   " + L("stored", item.Kept, item.Count);
            }
            else if (kind == "detail")
            {
                var hit = ((Row)results.SelectedItem).Hit;
                title = L("context"); hint = L("fullHint");
                body = hit.Source.Path + "\r\n" + L("line", hit.Line) + "\r\n\r\n" +
                    (hit.Before == null ? "" : "  " + hit.Before + "\r\n") + "> " + hit.Text +
                    (hit.After == null ? "" : "\r\n  " + hit.After);
            }
            else { title = L("helpTitle"); hint = L("helpHint"); body = L("helpBody"); }
            T("DialogTitle").Text = title;
            T("DialogHint").Text = hint;
            var text = (TextBox)Find("DialogText");
            text.Text = body;
            text.ScrollToHome();
            AutomationProperties.SetName(text, title);
            bool decision = kind == "review" || kind == "clear";
            B("Back").Content = L(decision ? "Back" : "close");
            B("Confirm").Content = L(kind == "clear" ? "Clear" : "Confirm");
            Show("Confirm", decision);
            returnFocus = Keyboard.FocusedElement;
            Show("Overlay", true);
            foreach (UIElement child in Root.Children) if (child != Find("Overlay")) child.IsEnabled = false;
            B("Back").Focus();
        }

        void Detail() { if (results.SelectedItem is Row) Modal("detail"); }

        void ClosePanel()
        {
            foreach (UIElement child in Root.Children) child.IsEnabled = true;
            Show("Overlay", false);
            ((TextBox)Find("DialogText")).Clear();
            panel = null;
            pending = null;
            if (returnFocus != null) Keyboard.Focus(returnFocus);
            returnFocus = null;
        }

        void Accept()
        {
            string kind = panel;
            string[] list = pending;
            ClosePanel();
            files.Clear();
            Result = null;
            notice = null;
            if (kind == "review") Add(list);
            else Refresh(false);
        }

        static ScrollViewer Scroll(DependencyObject node)
        {
            if (node is ScrollViewer) return (ScrollViewer)node;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                var child = Scroll(VisualTreeHelper.GetChild(node, i));
                if (child != null) return child;
            }
            return null;
        }

        void Refresh(bool preserve)
        {
            painting = true;
            int selected = preserve ? sources.SelectedIndex : -1;
            var scroll = Scroll(sources);
            double offset = preserve && scroll != null ? scroll.VerticalOffset : 0;
            sources.Items.Clear();
            foreach (var file in files) sources.Items.Add(FileRow(file));
            sources.SelectedIndex = selected;
            if (scroll != null) scroll.ScrollToVerticalOffset(offset);
            painting = false;
            RebuildRows(preserve);
            State();
        }

        void RebuildRows(bool preserve)
        {
            int selected = preserve ? results.SelectedIndex : -1;
            var scroll = Scroll(results);
            double offset = preserve && scroll != null ? scroll.VerticalOffset : 0;
            Source selectedFile = Selected;
            results.ItemsSource = Result == null ? null : Result.Hits
                .Where(h => selectedFile == null || h.Source == selectedFile)
                .Select(h => new Row(h, Result.Query, L("line", h.Line))).ToList();
            if (selected < results.Items.Count) results.SelectedIndex = selected;
            if (scroll != null) scroll.ScrollToVerticalOffset(offset);
        }

        ListBoxItem FileRow(Source file)
        {
            var stack = new StackPanel { Margin = new Thickness(9, 10, 9, 10) };
            var top = new DockPanel();
            if (file.Code == "ok")
            {
                var count = new TextBlock { Text = file.Count.ToString(), Foreground = Color("teal"),
                    FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 0, 0) };
                DockPanel.SetDock(count, Dock.Right);
                top.Children.Add(count);
            }
            var symbol = new System.Windows.Shapes.Path {
                Data = Geometry.Parse("M1 1H10L14 5V17H1Z M10 1V5H14 M4 9H11 M4 12H9"),
                Stroke = Color("accent"), StrokeThickness = 1.3, Margin = new Thickness(0, 1, 9, 0) };
            top.Children.Add(symbol);
            top.Children.Add(new TextBlock { Text = file.Name, FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis });
            stack.Children.Add(top);
            bool ok = file.Code == "ok";
            bool warn = !ok && file.Code != "ready";
            string info = ok ? file.Charset : L(file.Code);
            if (ok && file.Kept < file.Count) info = L("stored", file.Kept, file.Count);
            var meta = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var state = new TextBlock { Text = info, FontSize = 12, Foreground = warn ? Paint("#B4CAF8") : Color("muted") };
            DockPanel.SetDock(state, Dock.Right);
            meta.Children.Add(state);
            meta.Children.Add(new TextBlock { Text = file.Folder, FontSize = 12, Foreground = Color("muted"),
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 6, 0) });
            stack.Children.Add(meta);
            if (ok)
            {
                var lane = new Grid { Height = 9, Margin = new Thickness(1, 7, 1, 0) };
                lane.Children.Add(new Border { Height = 2, Background = Paint("#454B62") });
                var ticks = new GeometryGroup();
                foreach (int x in file.Marks.Select(line => (line - 1) * 200.0 / Math.Max(1, file.Lines - 1)).Select(v => (int)v).Distinct())
                    ticks.Children.Add(new RectangleGeometry(new Rect(x, 0, 2, 9)));
                if (ticks.Children.Count != 0)
                {
                    var plot = new Canvas { Width = 202, Height = 9 };
                    plot.Children.Add(new System.Windows.Shapes.Path { Data = ticks, Fill = Color("teal") });
                    lane.Children.Add(new Viewbox { Stretch = Stretch.Fill, Child = plot });
                }
                stack.Children.Add(lane);
            }
            var item = new ListBoxItem { Content = stack, ToolTip = file.Path + "\n" + info };
            AutomationProperties.SetName(item, file.Path + " " + info + (ok ? " " + L("summary", file.Count) : ""));
            return item;
        }

        void State()
        {
            bool has = files.Count > 0, enabled = !Busy && !writing, filtered = Selected != null;
            bool hits = results.Items.Count > 0;
            Show("DropHint", !has);
            Show("Sources", has);
            Show("FileActions", has);
            Show("FilterBar", filtered);
            Show("Prompt", query.Text.Length == 0);
            Show("Results", hits);
            Show("Empty", !hits);
            Show("Progress", Busy);
            Show("Detail", hits);
            Show("Artwork", !has && Root.ActualHeight >= 540);
            Show("Start", !Busy && !hits);
            B("Go").Content = L(Busy ? "Stop" : "Go");
            B("Go").IsEnabled = Busy || (enabled && has && query.Text.Length != 0);
            B("AddFiles").IsEnabled = B("Open").IsEnabled = B("Start").IsEnabled = enabled;
            B("Remove").IsEnabled = enabled && filtered;
            B("Clear").IsEnabled = B("Save").IsEnabled = enabled && has;
            B("Detail").IsEnabled = results.SelectedIndex >= 0;
            B("Export").IsEnabled = enabled && Result != null;
            query.IsEnabled = exact.IsEnabled = sources.IsEnabled = enabled;
            T("ScopeCount").Text = files.Count == 1 ? L("file") : L("files", files.Count);
            string heading = L("Summary");
            if (Result != null)
            {
                long count = filtered ? Selected.Count : Result.Total;
                heading = L(filtered ? (count == 1 ? "oneFiltered" : "filtered") : (count == 1 ? "one" : "summary"), count);
            }
            T("Summary").Text = heading;
            string warning = "";
            if (Result != null)
            {
                if (Result.Skipped > 0) warning = L(Result.Skipped == 1 ? "skipOne" : "skip", Result.Skipped);
                if (Result.Limited) warning += " " + L("limit");
            }
            if (notice == "addWarn" || notice == "invalid" || notice == "writeError" || notice == "scanError" || notice == "session")
                warning = L(notice, rejected) + " " + warning;
            T("Warning").Text = warning.Trim();
            Show("Warning", warning.Length > 0);
            B("Start").Content = L(has ? "find" : "Start");
            B("Start").Tag = has ? null : "M9 2V16 M2 9H16";
            string title = "EmptyTitle", hint = "EmptyText";
            if (Busy) { title = "running"; hint = "wait"; }
            else if (has && Result == null) { title = "startTitle"; hint = "startText"; }
            else if (Result != null && !hits)
            {
                if (filtered && Selected.Code != "ok") { title = Selected.Code; hint = "noneHint"; }
                else if (Result.Skipped == files.Count) { title = "noneRead"; hint = "noneHint"; }
                else if (filtered && Selected.Count > 0) { title = "notKept"; hint = "narrow"; }
                else { title = "noTitle"; hint = "noText"; }
            }
            T("EmptyTitle").Text = L(title);
            T("EmptyText").Text = L(hint);
            if (Busy) Progress();
            else if (notice != null) T("Status").Text = L(notice, rejected);
            else if (Result == null) T("Status").Text = L("idle");
            else T("Status").Text = filtered ? L("only") : L("done", files.Count - Result.Skipped, Result.Skipped, Result.Total);
            T("Status").ToolTip = T("Status").Text;
        }
    }
}
