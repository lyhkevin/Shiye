// SPDX-FileCopyrightText: 2026 lyhkevin
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Shiye
{
    public class InboxView : Grid
    {
        const string Ink = "#1F1F1F";
        const string Accent = "#4772FA";
        const string Muted = "#757575";
        const string Edge = "#EFEFEF";
        const int PageSize = 50;
        static readonly string[] PriorityNames = { "无优先级", "低优先级", "中优先级", "高优先级" };
        static readonly string[] PriorityColors = { "#B0B0B0", "#4772FA", "#FAA80C", "#D52B24" };

        readonly IList<Entry> items;
        readonly Action<Entry> select;
        readonly Action<string> add;
        readonly Action<Entry> toggleDone;
        readonly Action<Entry> edited;
        readonly TextBlock count;
        readonly Button sort;
        readonly Button searchToggle;
        readonly TextBox input;
        readonly TextBox searchInput;
        readonly Border inputBorder;
        readonly Border searchBorder;
        readonly DispatcherTimer searchDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        readonly ScrollViewer scroll;
        readonly StackPanel pendingRows = new StackPanel();
        readonly StackPanel doneRows = new StackPanel();
        readonly Button fold;
        readonly Button more;
        readonly TextBlock empty;
        bool byDate;
        bool showDone;
        bool showSearchDone;
        bool selectedWasDone;
        string query = "";
        int doneLimit = PageSize;
        Entry selected;
        readonly HashSet<Entry> finishing = new HashSet<Entry>();
        TaskBorder held;
        Point heldAt;
        bool heldInText, dragging;
        int dropIndex;
        DateTime dueDay;

        public InboxView(IList<Entry> items, Action<Entry> select, Action<string> add, Action<Entry> toggleDone, Action<Entry> edited = null)
        {
            this.items = items;
            this.select = select;
            this.add = add;
            this.toggleDone = toggleDone;
            this.edited = edited;
            Background = Ui.Brush("#FFFFFF");
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid heading = new Grid { Margin = new Thickness(20, 20, 14, 12) };
            heading.ColumnDefinitions.Add(new ColumnDefinition());
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel label = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            label.Children.Add(Ui.Txt("收集箱", 20, Ink, true));
            count = Ui.Txt("0", 14, "#A3A3A3");
            label.Children.Add(new Border {
                Background = Ui.Brush("#00FFFFFF"), CornerRadius = new CornerRadius(9), Padding = new Thickness(0),
                Margin = new Thickness(8, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = count,
                ToolTip = "未完成待办数" } );
            heading.Children.Add(label);
            searchToggle = Ui.Button(new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"),
                Text = "\uE721", FontSize = 15, Foreground = Ui.Brush(Muted) }, ToggleSearch);
            searchToggle.Width = searchToggle.Height = 32;
            searchToggle.Padding = new Thickness(0);
            searchToggle.ToolTip = "搜索标题或笔记";
            AutomationProperties.SetName(searchToggle, "搜索待办");
            SetColumn(searchToggle, 1);
            heading.Children.Add(searchToggle);
            sort = Ui.Button(Ui.Icon("sort", 16, Muted), delegate { byDate = !byDate; Refresh(selected); });
            sort.Width = 32;
            sort.Height = 32;
            sort.Padding = new Thickness(0);
            SetColumn(sort, 2);
            heading.Children.Add(sort);
            Children.Add(heading);

            Grid field = new Grid();
            field.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            field.ColumnDefinitions.Add(new ColumnDefinition());
            input = new TextBox {
                FontSize = 14, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                Foreground = Ui.Brush(Ink), Padding = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 10, 0) };
            SetColumn(input, 1);
            AutomationProperties.SetName(input, "添加待办");
            field.Children.Add(input);
            TextBlock hint = Ui.Txt("添加任务至“收集箱”，回车即可保存", 14, "#A3A3A3");
            SetColumn(hint, 1);
            hint.Margin = input.Margin;
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.IsHitTestVisible = false;
            field.Children.Add(hint);
            input.TextChanged += delegate { hint.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            input.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Return) { e.Handled = true; AddFromInput(); }
            };
            Button submit = Ui.Button(Ui.Icon("plus", 16, "#8C8C8C"), AddFromInput);
            submit.Width = 30;
            submit.Height = 28;
            submit.ToolTip = "添加待办（Enter）";
            AutomationProperties.SetName(submit, "添加待办");
            submit.Padding = new Thickness(0);
            submit.Margin = new Thickness(6, 0, 0, 0);
            field.Children.Add(submit);
            inputBorder = new Border {
                Height = 38, Margin = new Thickness(20, 0, 20, 10), CornerRadius = new CornerRadius(6),
                Background = Ui.Brush("#F5F5F5"), BorderBrush = Ui.Brush("#F5F5F5"), BorderThickness = new Thickness(1), Child = field };
            input.GotKeyboardFocus += delegate { inputBorder.BorderBrush = Ui.Brush(Accent); inputBorder.Background = Ui.Brush("#FFFFFF"); };
            input.LostKeyboardFocus += delegate { inputBorder.BorderBrush = inputBorder.Background = Ui.Brush("#F5F5F5"); };
            SetRow(inputBorder, 1);
            Children.Add(inputBorder);

            searchInput = new TextBox { FontSize = 14, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                Foreground = Ui.Brush(Ink), Padding = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(searchInput, "搜索标题或笔记");
            var searchField = new Grid { Margin = new Thickness(13, 0, 12, 0) };
            searchField.Children.Add(searchInput);
            var searchHint = Ui.Txt("搜索标题或笔记…", 14, "#A3A3A3");
            searchHint.IsHitTestVisible = false;
            searchField.Children.Add(searchHint);
            searchBorder = new Border { Height = 38, Margin = inputBorder.Margin, CornerRadius = new CornerRadius(6),
                BorderBrush = Ui.Brush(Accent), BorderThickness = new Thickness(1), Background = Brushes.White,
                Visibility = Visibility.Collapsed, Child = searchField };
            SetRow(searchBorder, 1);
            Children.Add(searchBorder);
            searchInput.TextChanged += delegate {
                searchHint.Visibility = searchInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                searchDelay.Stop();
                if (searchBorder.Visibility == Visibility.Visible) searchDelay.Start();
            };
            searchDelay.Tick += delegate { ApplySearch(); };
            searchInput.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { e.Handled = true; ToggleSearch(); }
                else if (e.Key == Key.Return) { e.Handled = true; ApplySearch(); }
            };
            var rows = new StackPanel();
            rows.Children.Add(pendingRows);
            pendingRows.PreviewMouseLeftButtonDown += Hold;
            pendingRows.PreviewMouseMove += DragMove;
            pendingRows.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (!dragging) { held = null; return; }
                e.Handled = true;
                pendingRows.ReleaseMouseCapture();
            };
            pendingRows.LostMouseCapture += delegate { EndDrag(); };
            empty = Ui.Txt("", 15, Muted);
            empty.Margin = new Thickness(12, 22, 0, 22);
            rows.Children.Add(empty);
            fold = Ui.Button(null, delegate {
                if (query.Length == 0) showDone = !showDone; else showSearchDone = !showSearchDone;
                doneLimit = PageSize;
                Refresh(selected);
            });
            fold.Margin = new Thickness(0, 14, 0, 2);
            fold.Padding = new Thickness(11, 8, 11, 8);
            fold.HorizontalAlignment = HorizontalAlignment.Left;
            rows.Children.Add(fold);
            rows.Children.Add(doneRows);
            more = Ui.Button(null, delegate { doneLimit += PageSize; Refresh(selected); });
            more.Foreground = Ui.Brush(Accent);
            more.Margin = new Thickness(12, 4, 0, 2);
            more.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetName(more, "显示更多已完成待办");
            rows.Children.Add(more);
            scroll = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false,
                Margin = new Thickness(12, 0, 6, 8), Padding = new Thickness(0, 0, 6, 12) };
            SetRow(scroll, 2);
            Children.Add(scroll);
            Refresh(null);
        }

        void ToggleSearch()
        {
            bool open = searchBorder.Visibility != Visibility.Visible;
            inputBorder.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            searchBorder.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            searchToggle.Background = Ui.Brush(open ? "#EDF2FE" : "#00000000");
            searchToggle.ToolTip = open ? "关闭搜索（Esc）" : "搜索标题或笔记";
            AutomationProperties.SetName(searchToggle, open ? "关闭搜索" : "搜索待办");
            if (open) searchInput.Focus();
            else { searchInput.Clear(); ApplySearch(); input.Focus(); }
        }

        void ApplySearch()
        {
            searchDelay.Stop();
            string newQuery = searchInput.Text.Trim();
            if (query == newQuery) return;
            query = newQuery;
            showSearchDone = true;
            doneLimit = PageSize;
            Refresh(selected);
            scroll.ScrollToTop();
        }

        bool Matches(Entry item)
        {
            return query.Length == 0 || (item.Title ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || (item.Note ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void AddFromInput()
        {
            string title = input.Text.Trim();
            if (title.Length == 0) { input.Focus(); return; }
            add(title);
            input.Clear();
        }

        public void Refresh(Entry selected)
        {
            bool changedSelection = selected != null && selected != this.selected;
            if (changedSelection && !Matches(selected)) {
                query = "";
                searchInput.Clear();
                searchDelay.Stop();
                doneLimit = PageSize;
            }
            bool revealSelected = selected != null && selected.Done && (changedSelection || !selectedWasDone);
            if (revealSelected) { if (query.Length == 0) showDone = true; else showSearchDone = true; }
            this.selected = selected;
            selectedWasDone = selected != null && selected.Done;
            double offset = scroll.VerticalOffset;
            List<Entry> pending = new List<Entry>();
            List<Entry> done = new List<Entry>();
            foreach (Entry item in items) {
                if (Matches(item)) (item.Done && !finishing.Contains(item) ? done : pending).Add(item);
            }
            DateTime nowUtc = DateTime.UtcNow;
            dueDay = Beijing.FromUtc(nowUtc).Date;
            if (byDate) pending = pending.OrderBy(delegate(Entry e) { return e.ReminderUtc ?? DateTime.MaxValue; }).ToList();
            else pending = pending.OrderBy(delegate(Entry e) { return Due(e) ? 0 : 1; }).ToList();
            count.Text = pending.Count(delegate(Entry e) { return !e.Done; }).ToString();
            ((Border)count.Parent).ToolTip = query.Length == 0 ? "未完成待办数" : "匹配的未完成待办数";
            sort.ToolTip = byDate ? "按提醒时间排列，点击切换为添加顺序" : "按添加顺序排列，点击切换为提醒时间";
            AutomationProperties.SetName(sort, (string)sort.ToolTip);
            sort.Background = Ui.Brush(byDate ? "#EDF2FE" : "#FFFFFF");

            SyncRows(pendingRows, pending, nowUtc);
            empty.Visibility = pending.Count == 0 && (query.Length == 0 || done.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
            empty.Text = query.Length != 0 ? "没有匹配的待办" : items.Count == 0 ? "还没有待办" : "全部待办已完成";
            bool expanded = query.Length == 0 ? showDone : showSearchDone;
            fold.Visibility = done.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (done.Count != 0) {
                StackPanel completed = new StackPanel { Orientation = Orientation.Horizontal };
                completed.Children.Add(Ui.Icon(expanded ? "chevron" : "right", 13, Muted));
                TextBlock completedLabel = Ui.Txt("已完成", 13, Muted, true);
                completedLabel.Margin = new Thickness(6, 0, 7, 0);
                completed.Children.Add(completedLabel);
                completed.Children.Add(Ui.Txt(done.Count.ToString(), 12, "#A3A3A3"));
                fold.Content = completed;
                AutomationProperties.SetName(fold, expanded ? "收起已完成待办" : "展开已完成待办");
            }
            // Stable ordering keeps undated tasks between local completions and imported history.
            List<Entry> page = expanded
                ? done.OrderBy(e => e.ImportedCompletion).ThenByDescending(e => e.CompletedUtc).Take(doneLimit).ToList()
                : new List<Entry>();
            SyncRows(doneRows, page, nowUtc);
            more.Visibility = expanded && page.Count < done.Count ? Visibility.Visible : Visibility.Collapsed;
            if (more.Visibility == Visibility.Visible) more.Content = "显示更多  ·  " + page.Count + " / " + done.Count;
            scroll.ScrollToVerticalOffset(offset);
            if (changedSelection || revealSelected) {
                StackPanel section = selected.Done ? doneRows : pendingRows;
                FrameworkElement row = section.Children.OfType<FrameworkElement>().FirstOrDefault(
                    delegate(FrameworkElement item) { return object.ReferenceEquals(item.Tag, selected); });
                if (row != null && IsVisible && IsLoaded) {
                    scroll.UpdateLayout();
                    row.BringIntoView();
                }
            }
        }

        // Edit and paging callbacks keep every unaffected task's controls in place.
        // Tasks due today or earlier in Beijing time are shown first without changing the saved order.
        bool Due(Entry entry)
        {
            return entry.ReminderUtc.HasValue && Beijing.FromUtc(entry.ReminderUtc.Value).Date <= dueDay;
        }

        void SyncRows(StackPanel section, IList<Entry> visible, DateTime nowUtc)
        {
            var existing = section.Children.Cast<TaskBorder>().ToDictionary(row => (Entry)row.Tag);
            DateTime day = Beijing.FromUtc(nowUtc).Date;
            for (int index = 0; index < visible.Count; index++) {
                Entry item = visible[index];
                bool active = item == selected;
                TaskBorder row;
                if (!existing.TryGetValue(item, out row) || !row.Matches(item, active, day)) row = TaskRow(item, nowUtc);
                if (index < section.Children.Count && section.Children[index] == row) continue;
                if (row.Parent == section) section.Children.Remove(row);
                if (index < section.Children.Count && ((TaskBorder)section.Children[index]).Tag == item)
                    section.Children.RemoveAt(index);
                section.Children.Insert(index, row);
            }
            while (section.Children.Count > visible.Count) section.Children.RemoveAt(section.Children.Count - 1);
        }

        sealed class TaskBorder : Border
        {
            public string ShownTitle;
            public bool Done, Mail, HasNote, Active;
            public DateTime? Reminder;
            public DateTime Day;
            public int Priority;
            public Border Check;
            public double Shift;
            public TextBox Rename;
            public bool Matches(Entry e, bool active, DateTime day)
            {
                return ShownTitle == e.Title && Done == e.Done && Mail == e.IsMail && HasNote == !string.IsNullOrEmpty(e.Note)
                    && Active == active && Priority == e.Priority && Reminder == e.ReminderUtc && (!Reminder.HasValue || Day == day);
            }
        }

        TaskBorder TaskRow(Entry entry, DateTime nowUtc)
        {
            bool active = entry == selected;
            Grid row = new Grid { MinHeight = 40, Margin = new Thickness(7, 0, 8, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            int level = Math.Max(0, Math.Min(3, entry.Priority));
            string tone = PriorityColors[level];
            Border check = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(3),
                BorderThickness = new Thickness(1.5), BorderBrush = Ui.Brush(entry.Done ? "#C2C2C2" : tone),
                Background = Ui.Brush(entry.Done ? "#C2C2C2" : level == 0 ? "#FFFFFF" : "#22" + tone.Substring(1)) };
            if (entry.Done) check.Child = Ui.Icon("check", 12, "#FFFFFF");
            Grid mark = new Grid();
            mark.Children.Add(check);
            Button toggle = Ui.Button(mark, delegate { Toggle(entry); });
            toggle.Padding = new Thickness(0);
            toggle.Width = 30;
            toggle.Height = 34;
            toggle.ToolTip = entry.Done ? "设为未完成" : "标记为完成";
            AutomationProperties.SetName(toggle, toggle.ToolTip + "：" + entry.Title);
            row.Children.Add(toggle);

            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition());
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock title = Ui.Txt(string.IsNullOrWhiteSpace(entry.Title) ? "无标题待办" : entry.Title, 14,
                entry.Done ? "#A3A3A3" : Ink);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.TextWrapping = TextWrapping.NoWrap;
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = new Thickness(3, 0, 6, 0);
            if (entry.Done) title.TextDecorations = TextDecorations.Strikethrough;
            content.Children.Add(title);
            TextBox rename = null;
            if (active) {
                title.Visibility = Visibility.Collapsed;
                rename = new TextBox { Text = title.Text, Margin = new Thickness(1, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                    TextDecorations = title.TextDecorations, ToolTip = "点击修改标题" };
                EditorView.StyleInput(rename, 14, entry.Done ? "#A3A3A3" : Ink);
                AutomationProperties.SetName(rename, "修改标题");
                content.Children.Add(rename);
            }
            StackPanel info = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (entry.IsMail || !string.IsNullOrEmpty(entry.Note)) {
                FrameworkElement kind = Ui.Icon(entry.IsMail ? "mail" : "note", 13, "#A3A3A3");
                kind.ToolTip = entry.IsMail ? "项目邮件" : "包含笔记";
                kind.Margin = new Thickness(2, 0, 4, 0);
                info.Children.Add(kind);
            }
            if (entry.ReminderUtc.HasValue && !entry.Done) info.Children.Add(ReminderBadge(entry, nowUtc));
            SetColumn(info, 1);
            content.Children.Add(info);
            FrameworkElement body = content;
            if (!active) {
                Button open = Ui.Button(content, delegate { select(entry); EditTitle(); });
                open.Padding = new Thickness(0);
                open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                open.VerticalContentAlignment = VerticalAlignment.Stretch;
                open.ToolTip = entry.Title;
                AutomationProperties.SetName(open, entry.Title);
                body = open;
            }
            SetColumn(body, 1);
            row.Children.Add(body);
            if (!entry.Done && Due(entry))
                row.Children.Add(new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(-6, 7, 0, 7),
                    HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false,
                    Background = Ui.Brush(Beijing.FromUtc(entry.ReminderUtc.Value).Date < dueDay ? "#E5484D" : Accent) });
            TaskBorder outer = new TaskBorder { Tag = entry, ShownTitle = entry.Title, Done = entry.Done, Mail = entry.IsMail,
                HasNote = !string.IsNullOrEmpty(entry.Note), Active = active, Reminder = entry.ReminderUtc, Day = Beijing.FromUtc(nowUtc).Date,
                Check = check, Rename = rename, Priority = entry.Priority, ContextMenu = PriorityMenu(entry), Child = row, CornerRadius = new CornerRadius(active ? 6 : 0),
                Background = Ui.Brush(active ? "#EDF2FE" : "#FFFFFF"), BorderBrush = Ui.Brush(active ? "#EDF2FE" : "#F5F5F5"),
                BorderThickness = new Thickness(0, 0, 0, 1) };
            if (rename != null) {
                rename.ContextMenu = outer.ContextMenu;
                rename.TextChanged += delegate {
                    string value = string.IsNullOrWhiteSpace(rename.Text) ? "无标题待办" : rename.Text;
                    if (entry.Title == value) return;
                    entry.Title = outer.ShownTitle = value;
                    if (edited != null) edited(entry);
                };
                rename.LostKeyboardFocus += delegate { if (string.IsNullOrWhiteSpace(rename.Text)) rename.Text = entry.Title; };
                rename.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.Key == Key.Return || e.Key == Key.Escape) { e.Handled = true; Keyboard.ClearFocus(); }
                };
            }
            return outer;
        }

        // Pending rows are reordered by hand only while they are shown in list order.
        void Hold(object sender, MouseButtonEventArgs e)
        {
            held = null;
            heldInText = false;
            if (byDate) return;
            for (DependencyObject at = e.OriginalSource as Visual; at != null && at != pendingRows; at = VisualTreeHelper.GetParent(at)) {
                if (at is TextBox) heldInText = true;
                held = at as TaskBorder ?? held;
            }
            heldAt = e.GetPosition(pendingRows);
        }

        // Text selection stays inside its row, so a title being edited is dragged by pulling it out of the row.
        void DragMove(object sender, MouseEventArgs e)
        {
            if (held == null) return;
            if (e.LeftButton != MouseButtonState.Pressed || held.Parent != pendingRows) {
                if (dragging) pendingRows.ReleaseMouseCapture(); else held = null;
                return;
            }
            double y = e.GetPosition(pendingRows).Y;
            if (!dragging) {
                double top = held.TranslatePoint(new Point(), pendingRows).Y;
                if (heldInText ? y >= top && y <= top + held.ActualHeight : Math.Abs(y - heldAt.Y) < 5) return;
                if (!pendingRows.CaptureMouse()) { held = null; return; }
                dragging = true;
                pendingRows.Cursor = Cursors.Hand;
                Panel.SetZIndex(held, 1);
                held.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.28 };
            }
            double home = VisualTreeHelper.GetOffset(held).Y;
            double lifted = Math.Max(-6, Math.Min(pendingRows.ActualHeight - held.ActualHeight + 6, home + y - heldAt.Y));
            held.RenderTransform = new TranslateTransform(0, lifted - home);
            Place(lifted + held.ActualHeight / 2);
            double edge = e.GetPosition(scroll).Y;
            if (edge < 24) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - 12);
            else if (edge > scroll.ViewportHeight - 24) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 12);
            e.Handled = true;
        }

        // The lifted row follows the pointer while the rows it passes slide into the gap it left.
        void Place(double center)
        {
            int from = pendingRows.Children.IndexOf(held), at = 0;
            dropIndex = 0;
            foreach (TaskBorder row in pendingRows.Children)
                if (row != held && center > VisualTreeHelper.GetOffset(row).Y + row.ActualHeight / 2) dropIndex++;
            int dueCount = pendingRows.Children.Cast<TaskBorder>().Count(row => Due((Entry)row.Tag));
            dropIndex = Due((Entry)held.Tag) ? Math.Min(dropIndex, dueCount - 1) : Math.Max(dropIndex, dueCount);
            foreach (TaskBorder row in pendingRows.Children) {
                if (row == held) continue;
                int was = at < from ? at : at + 1;
                double shift = was < from && at >= dropIndex ? held.ActualHeight : was > from && at < dropIndex ? -held.ActualHeight : 0;
                at++;
                if (row.Shift == shift) continue;
                row.Shift = shift;
                if (!(row.RenderTransform is TranslateTransform)) row.RenderTransform = new TranslateTransform();
                row.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(shift, TimeSpan.FromMilliseconds(140)) {
                    EasingFunction = new QuadraticEase() });
            }
        }

        // Writes the shown order back into the slots these tasks already occupy in the shared list, due tasks and the rest separately.
        void EndDrag()
        {
            if (!dragging) return;
            dragging = false;
            TaskBorder row = held;
            held = null;
            row.Effect = null;
            pendingRows.Cursor = null;
            Panel.SetZIndex(row, 0);
            foreach (TaskBorder each in pendingRows.Children.OfType<TaskBorder>().Concat(new[] { row })) {
                each.Shift = 0;
                each.RenderTransform = null;
            }
            bool moved = false;
            if (row.Parent == pendingRows) {
                if (pendingRows.Children.IndexOf(row) != dropIndex) {
                    pendingRows.Children.Remove(row);
                    pendingRows.Children.Insert(dropIndex, row);
                }
                var order = pendingRows.Children.Cast<TaskBorder>().Select(r => (Entry)r.Tag).ToList();
                var shown = new HashSet<Entry>(order);
                var due = new Queue<Entry>(order.Where(Due));
                var rest = new Queue<Entry>(order.Where(e => !Due(e)));
                for (int i = 0; i < items.Count; i++) {
                    if (!shown.Contains(items[i])) continue;
                    Entry next = (Due(items[i]) ? due : rest).Dequeue();
                    moved |= items[i] != next;
                    items[i] = next;
                }
            }
            Refresh(selected);
            if (moved && edited != null) edited((Entry)row.Tag);
        }

        ContextMenu PriorityMenu(Entry entry)
        {
            var menu = new ContextMenu();
            for (int level = 3; level >= 0; level--) {
                int value = level;
                var item = new MenuItem { Header = PriorityNames[level], IsChecked = entry.Priority == level,
                    Foreground = Ui.Brush(level == 0 ? Muted : PriorityColors[level]) };
                item.Click += delegate {
                    if (entry.Priority == value) return;
                    entry.Priority = value;
                    Refresh(selected);
                    if (edited != null) edited(entry);
                };
                menu.Items.Add(item);
            }
            return menu;
        }

        // The clicked row is rebuilt with an editable title, so the caret is placed once it exists.
        void EditTitle()
        {
            Dispatcher.BeginInvoke(new Action(delegate {
                TaskBorder row = pendingRows.Children.OfType<TaskBorder>().Concat(doneRows.Children.OfType<TaskBorder>())
                    .FirstOrDefault(delegate(TaskBorder item) { return item.Rename != null; });
                if (row == null) return;
                row.Rename.Focus();
                row.Rename.CaretIndex = row.Rename.Text.Length;
            }), DispatcherPriority.Input);
        }

        // A finished task keeps its place for a moment so the effect plays where it was clicked.
        void Toggle(Entry entry)
        {
            bool finish = !entry.Done;
            if (finish) finishing.Add(entry);
            toggleDone(entry);
            if (!finish || !entry.Done) { finishing.Remove(entry); return; }
            Ui.Ding();
            Refresh(selected);
            TaskBorder row = pendingRows.Children.OfType<TaskBorder>().FirstOrDefault(
                delegate(TaskBorder item) { return object.ReferenceEquals(item.Tag, entry); });
            if (row != null) Celebrate(row.Check);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
            timer.Tick += delegate { timer.Stop(); if (finishing.Remove(entry)) Refresh(selected); };
            timer.Start();
        }

        static void Celebrate(Border check)
        {
            Grid mark = (Grid)check.Parent;
            Point center = new Point(0.5, 0.5);
            Duration time = TimeSpan.FromMilliseconds(480);
            var slow = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            check.Background = check.BorderBrush = Ui.Brush(Accent);
            var pop = new ScaleTransform(1, 1);
            check.RenderTransformOrigin = center;
            check.RenderTransform = pop;
            var grow = new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(380)) {
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.9 } };
            pop.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            pop.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            var fade = new DoubleAnimation(0.8, 0, time);
            var spread = new ScaleTransform(1, 1);
            var ring = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), BorderBrush = Ui.Brush(Accent),
                BorderThickness = new Thickness(1.5), IsHitTestVisible = false, RenderTransformOrigin = center, RenderTransform = spread, Opacity = 0 };
            mark.Children.Add(ring);
            var widen = new DoubleAnimation(1, 2.8, time) { EasingFunction = slow };
            spread.BeginAnimation(ScaleTransform.ScaleXProperty, widen);
            spread.BeginAnimation(ScaleTransform.ScaleYProperty, widen);
            ring.BeginAnimation(OpacityProperty, fade);
            for (int i = 0; i < 6; i++) {
                double angle = Math.PI * (i / 3.0 + 1 / 6.0);
                var fly = new TranslateTransform();
                var spark = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), IsHitTestVisible = false,
                    Background = Ui.Brush(i % 2 == 0 ? Accent : "#FFB000"), RenderTransform = fly, Opacity = 0 };
                mark.Children.Add(spark);
                fly.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, Math.Cos(angle) * 17, time) { EasingFunction = slow });
                fly.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, Math.Sin(angle) * 17, time) { EasingFunction = slow });
                spark.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, time));
            }
        }

        static Border ReminderBadge(Entry entry, DateTime nowUtc)
        {
            DateTime local = Beijing.FromUtc(entry.ReminderUtc.Value), day = Beijing.FromUtc(nowUtc).Date;
            bool today = local.Date == day, late = local.Date < day;
            string color = late ? "#E5484D" : Accent, ink = today || late ? "#FFFFFF" : color;
            string date = local.ToString(local.Year == day.Year ? "M月d日" : "yyyy年M月d日");
            StackPanel badge = new StackPanel { Orientation = Orientation.Horizontal };
            if (today || late) badge.Children.Add(Ui.Icon("bell", 13, ink));
            TextBlock time = Ui.Txt(today ? "今天 " + local.ToString("HH:mm") : late ? "已过期 " + date : date, 12, ink, today || late);
            time.Margin = new Thickness(4, 0, 0, 0);
            badge.Children.Add(time);
            string tip = (today ? "今日提醒 · " : late ? "已过期 · " : "提醒 · ") + local.ToString("yyyy-MM-dd HH:mm") + "（北京时间）";
            if (!today && !late) return new Border { Child = badge, Background = Brushes.Transparent, Padding = new Thickness(4, 0, 2, 0), ToolTip = tip };
            return new Border { Child = badge, Background = Ui.Brush(color), CornerRadius = new CornerRadius(10), Padding = new Thickness(7, 2, 8, 2),
                Margin = new Thickness(4, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = tip };
        }
    }
}
