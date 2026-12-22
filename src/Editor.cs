// SPDX-FileCopyrightText: 2026 lyhkevin
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shiye
{
    public class EditorView : Grid
    {
        private const string Ink = "#1F1F1F";
        private const string TextColor = "#3D3D3D";
        private const string Muted = "#757575";
        private const string Green = "#4772FA";
        private const string SoftGreen = "#EDF2FE";
        private const string Neutral = "#F3F3F3";
        private const string Untitled = "无标题待办";

        private readonly Action<Entry> changed;
        private readonly Grid page = new Grid();
        private readonly StackPanel empty = new StackPanel();
        private readonly TextBox title = new TextBox();
        private static readonly Regex ImageMark = new Regex(@"!\[\]\((attachments/pasted/[0-9a-f]{32}\.png)\)");
        private readonly Grid body = new Grid { Margin = new Thickness(24, 12, 14, 12) };
        private readonly ConditionalWeakTable<Entry, RichTextBox> editedNotes = new ConditionalWeakTable<Entry, RichTextBox>();
        private RichTextBox note;
        private readonly Border ruler = new Border { Height = 0, Margin = new Thickness(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Top };
        private string shown = "";
        private readonly TextBlock hint, count, saveText;
        private readonly Border saveDot;
        private readonly Button typeButton, reminderButton, detailsButton;
        private Entry current;
        private bool switching;
        private string lastReminderKey;
        private bool? lastMail;

        public EditorView(Action<Entry> changed, Action<Entry> setReminder,
            Action<Entry> toggleDone, Action<Entry> deleteTask)
        {
            this.changed = changed;
            Background = Ui.Brush("#FFFFFF");
            Children.Add(page);
            for (int i = 0; i < 6; i++) page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.RowDefinitions[4].Height = new GridLength(1, GridUnitType.Star);

            var top = new Grid { Margin = new Thickness(24, 12, 14, 6) };
            top.ColumnDefinitions.Add(new ColumnDefinition());
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var deleteButton = Ui.Button(Ui.Icon("trash", 16, Muted), delegate {
                if (current != null) deleteTask(current);
            }, "#FFFFFF", Muted);
            deleteButton.ToolTip = "删除这条待办";
            AutomationProperties.SetName(deleteButton, "删除这条待办");
            deleteButton.Width = 32;
            deleteButton.Height = 32;
            deleteButton.Padding = new Thickness(0);
            deleteButton.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(deleteButton, 1);
            top.Children.Add(deleteButton);

            StyleInput(title, 20, Ink);
            title.TextWrapping = TextWrapping.Wrap;
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(24, 18, 24, 0);
            title.MaxHeight = 110;
            title.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            title.ToolTip = "点击编辑任务标题";
            AutomationProperties.SetName(title, "任务标题");
            title.TextChanged += TitleChanged;
            title.LostKeyboardFocus += delegate { NormalizeTitle(); };
            title.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Enter) { note.Focus(); e.Handled = true; }
            };
            AddRow(title, 2);

            var meta = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            typeButton = Ui.Button(null, OpenTypeMenu, Neutral, TextColor);
            typeButton.ToolTip = "选择待办类型";
            typeButton.Padding = new Thickness(10, 4, 9, 4);
            typeButton.Margin = new Thickness(0, 0, 8, 5);
            reminderButton = Ui.Button(null, delegate {
                if (current != null) setReminder(current);
            }, SoftGreen, Green);
            reminderButton.Padding = new Thickness(10, 4, 10, 4);
            reminderButton.Margin = new Thickness(0, 0, 0, 5);
            meta.Children.Add(typeButton);
            meta.Children.Add(reminderButton);
            detailsButton = Ui.Button(Label("list", "原始详情", 12, Muted), ShowOriginalDetails, Neutral, Muted);
            detailsButton.Margin = new Thickness(8, 0, 0, 5);
            detailsButton.Padding = new Thickness(10, 4, 10, 4);
            detailsButton.Visibility = Visibility.Collapsed;
            AutomationProperties.SetName(detailsButton, "查看滴答清单原始详情");
            meta.Children.Add(detailsButton);
            top.Children.Add(meta);
            AddRow(top, 0);

            var rule = Ui.Line();
            AddRow(rule, 1);

            note = CreateNote();
            body.Children.Add(ruler);
            hint = Ui.Txt("写下笔记…", 14, "#A3A3A3");
            hint.IsHitTestVisible = false;
            hint.VerticalAlignment = VerticalAlignment.Top;
            hint.Margin = new Thickness(0, 2, 0, 0);
            body.Children.Add(note);
            body.Children.Add(hint);
            AddRow(body, 4);

            var footer = new Grid { Margin = new Thickness(24, 0, 24, 12) };
            footer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            footer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            footer.Children.Add(Ui.Line());
            count = Ui.Txt("0 字", 12, Muted);
            count.Margin = new Thickness(0, 10, 0, 0);
            Grid.SetRow(count, 1);
            footer.Children.Add(count);
            var saveMark = new StackPanel { Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
            saveDot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            saveText = Ui.Txt("已保存", 12, Muted);
            saveMark.Children.Add(saveDot);
            saveMark.Children.Add(saveText);
            Grid.SetRow(saveMark, 1);
            footer.Children.Add(saveMark);
            AddRow(footer, 5);

            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            var icon = new Border { Background = Ui.Brush(SoftGreen), CornerRadius = new CornerRadius(13),
                Width = 48, Height = 48, HorizontalAlignment = HorizontalAlignment.Center,
                Child = Ui.Icon("note", 23, Green) };
            empty.Children.Add(icon);
            var emptyLabel = Ui.Txt("选择待办以编辑笔记", 15, Muted);
            emptyLabel.Margin = new Thickness(0, 14, 0, 0);
            empty.Children.Add(emptyLabel);
            Children.Add(empty);
            ShowSaved(true);
            Select(null);
        }

        private static StackPanel Label(string iconName, string text, double size, string color, bool bold = false)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(Ui.Icon(iconName, size + 2, color));
            var caption = Ui.Txt(text, size, color, bold);
            caption.Margin = new Thickness(7, 0, 0, 0);
            caption.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(caption);
            return line;
        }

        private void AddRow(FrameworkElement element, int index)
        {
            Grid.SetRow(element, index);
            page.Children.Add(element);
        }

        internal static void StyleInput(TextBoxBase box, double size, string color)
        {
            box.BorderThickness = new Thickness(0);
            box.Padding = new Thickness(0);
            box.FontSize = size;
            box.Foreground = Ui.Brush(color);
            box.Background = Brushes.Transparent;
            box.CaretBrush = Ui.Brush(Green);
            box.SelectionBrush = Ui.Brush("#B5C7FD");
            box.VerticalContentAlignment = VerticalAlignment.Top;
            box.FocusVisualStyle = null;
            var viewer = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            viewer.SetValue(FrameworkElement.FocusableProperty, false);
            var template = new ControlTemplate(box.GetType());
            template.VisualTree = viewer;
            box.Template = template;
        }

        private RichTextBox CreateNote()
        {
            var box = new RichTextBox { AutoWordSelection = false, IsDocumentEnabled = true,
                Margin = new Thickness(-3, 0, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            StyleInput(box, 14, TextColor);
            var paragraph = new Style(typeof(Paragraph));
            paragraph.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0)));
            paragraph.Setters.Add(new Setter(Block.LineHeightProperty, 24.0));
            box.Resources.Add(typeof(Paragraph), paragraph);
            box.Document = new FlowDocument { PagePadding = new Thickness(0) };
            DataObject.AddPastingHandler(box, PasteIntoNote);
            foreach (var format in new [] { EditingCommands.ToggleBold, EditingCommands.ToggleItalic, EditingCommands.ToggleUnderline })
                box.CommandBindings.Add(new CommandBinding(format, delegate { }));
            AutomationProperties.SetName(box, "任务笔记内容");
            box.TextChanged += NoteChanged;
            return box;
        }

        private void SwitchNote(Entry item)
        {
            // The native undo stack belongs to the control and is lost when its document is replaced.
            var previous = note;
            bool keep = current != null && (note.CanUndo || note.CanRedo);
            if (keep) editedNotes.Add(current, note);
            RichTextBox saved = null;
            bool restore = item != null && editedNotes.TryGetValue(item, out saved);
            note = restore ? saved : keep ? CreateNote() : previous;
            if (previous != note) {
                body.Children.Remove(previous);
                body.Children.Insert(1, note);
            }
            if (restore) {
                editedNotes.Remove(item);
                shown = ReadNote();
            } else {
                note.IsUndoEnabled = false;
                try { ShowNote(item == null ? "" : item.Note); }
                finally { note.IsUndoEnabled = true; }
                note.CaretPosition = note.Document.ContentStart;
                note.ScrollToHome();
            }
        }

        public void Select(Entry item)
        {
            page.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
            empty.Visibility = item == null ? Visibility.Visible : Visibility.Collapsed;
            if (Object.ReferenceEquals(current, item)) { RefreshStatus(); return; }
            switching = true;
            try {
                SwitchNote(item);
                current = item;
                title.IsUndoEnabled = false;
                title.Text = item == null ? "" : (String.IsNullOrWhiteSpace(item.Title) ? Untitled : item.Title);
                title.CaretIndex = 0;
            } finally {
                title.IsUndoEnabled = true;
                switching = false;
            }
            lastMail = null;
            lastReminderKey = null;
            UpdateNoteInfo();
            RefreshStatus();
        }

        private void NormalizeTitle()
        {
            if (switching || current == null || !String.IsNullOrWhiteSpace(title.Text)) return;
            title.Text = Untitled;
        }

        public void RefreshTitle()
        {
            if (current == null || title.Text == current.Title) return;
            switching = true;
            try { title.Text = current.Title; } finally { switching = false; }
        }

        public void FocusTitle()
        {
            if (current == null) return;
            title.Focus();
            title.SelectAll();
        }

        private void TitleChanged(object sender, TextChangedEventArgs e)
        {
            if (switching || current == null) return;
            var value = String.IsNullOrWhiteSpace(title.Text) ? Untitled : title.Text;
            if (current.Title == value) return;
            current.Title = value;
            changed(current);
        }

        private void NoteChanged(object sender, TextChangedEventArgs e)
        {
            if (switching || current == null || sender != note) return;
            var value = ReadNote();
            if (value == shown) return;
            shown = value;
            current.Note = value;
            UpdateNoteInfo();
            changed(current);
        }

        public string NoteText
        {
            get { return ReadNote(); }
            set
            {
                switching = true;
                try { ShowNote(value); } finally { switching = false; }
                shown = null;
                NoteChanged(note, null);
            }
        }

        // Notes stay plain text; a pasted picture is stored as a file and referenced by a marker.
        private void ShowNote(string text)
        {
            note.Document.Blocks.Clear();
            foreach (string line in (text ?? "").Replace("\r\n", "\n").Split('\n')) {
                var paragraph = new Paragraph();
                int at = 0;
                foreach (Match mark in ImageMark.Matches(line)) {
                    if (mark.Index > at) paragraph.Inlines.Add(new Run(line.Substring(at, mark.Index - at)));
                    paragraph.Inlines.Add(new InlineUIContainer(Picture(mark.Groups[1].Value)));
                    at = mark.Index + mark.Length;
                }
                if (at < line.Length) paragraph.Inlines.Add(new Run(line.Substring(at)));
                note.Document.Blocks.Add(paragraph);
            }
            shown = ReadNote();
        }

        private string ReadNote()
        {
            var text = new StringBuilder();
            foreach (Block block in note.Document.Blocks) {
                if (block != note.Document.Blocks.FirstBlock) text.Append("\r\n");
                var paragraph = block as Paragraph;
                if (paragraph != null) ReadInlines(paragraph.Inlines, text);
                else text.Append(new TextRange(block.ContentStart, block.ContentEnd).Text);
            }
            return text.ToString();
        }

        private static void ReadInlines(InlineCollection inlines, StringBuilder text)
        {
            foreach (Inline inline in inlines) {
                var run = inline as Run;
                var span = inline as Span;
                var holder = inline as InlineUIContainer;
                if (run != null) text.Append(run.Text);
                else if (span != null) ReadInlines(span.Inlines, text);
                else if (inline is LineBreak) text.Append("\r\n");
                else if (holder != null && holder.Child is FrameworkElement && ((FrameworkElement)holder.Child).Tag is string)
                    text.Append("![](" + ((FrameworkElement)holder.Child).Tag + ")");
            }
        }

        private FrameworkElement Picture(string relative)
        {
            string path = AttachmentPath(Store.DefaultDirectory, relative);
            BitmapImage source = null;
            if (path != null) {
                try {
                    source = new BitmapImage();
                    source.BeginInit();
                    source.CacheOption = BitmapCacheOption.OnLoad;
                    source.UriSource = new Uri(path);
                    source.EndInit();
                    source.Freeze();
                } catch (NotSupportedException) { source = null; }
                  catch (IOException) { source = null; }
            }
            if (source == null) return new TextBlock { Text = "[图片缺失]", Foreground = Ui.Brush("#A3A3A3"), Tag = relative };
            var image = new Image { Source = source, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                MaxHeight = 420, Margin = new Thickness(0, 4, 0, 4), Tag = relative, Cursor = Cursors.Hand, ToolTip = "双击查看原图" };
            image.SetBinding(MaxWidthProperty, new Binding("ActualWidth") { Source = ruler });
            image.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (e.ClickCount != 2) return;
                e.Handled = true;
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
                catch (Win32Exception) { }
            };
            return image;
        }

        private void PasteIntoNote(object sender, DataObjectPastingEventArgs e)
        {
            if (sender != note) return;
            var images = new System.Collections.Generic.List<BitmapSource>();
            try {
                var data = e.SourceDataObject;
                var files = data.GetData(DataFormats.FileDrop) as string[];
                var png = data.GetData("PNG") as Stream;
                if (files != null) {
                    foreach (string file in files) {
                        if (!Regex.IsMatch(file, @"\.(png|jpe?g|bmp|gif|tiff?|webp)$", RegexOptions.IgnoreCase)) continue;
                        using (var stream = File.OpenRead(file))
                            images.Add(BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
                    }
                }
                else if (png != null) images.Add(BitmapFrame.Create(png, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
                else if (data.GetDataPresent(DataFormats.Bitmap)) images.Add(data.GetData(DataFormats.Bitmap) as BitmapSource);
                if (images.Count == 0 || images.Contains(null)) {
                    if (data.GetDataPresent(DataFormats.UnicodeText)) e.FormatToApply = DataFormats.UnicodeText;
                    return;
                }
                e.CancelCommand();
                string folder = Path.Combine(Store.DefaultDirectory, "attachments", "pasted");
                Directory.CreateDirectory(folder);
                using (note.DeclareChangeBlock()) {
                    note.Selection.Text = "";
                    TextPointer caret = note.Selection.Start;
                    foreach (BitmapSource image in images) {
                        string name = Guid.NewGuid().ToString("N") + ".png";
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(image));
                        using (var file = File.Create(Path.Combine(folder, name))) encoder.Save(file);
                        caret = new InlineUIContainer(Picture("attachments/pasted/" + name), caret).ElementEnd;
                    }
                    note.CaretPosition = caret;
                }
            } catch (Exception error) {
                if (!(error is IOException || error is UnauthorizedAccessException || error is NotSupportedException
                    || error is System.Runtime.InteropServices.ExternalException)) throw;
                MessageBox.Show(Window.GetWindow(this), "无法粘贴这张图片。\n\n" + error.Message, "粘贴图片", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void UpdateNoteInfo()
        {
            var body = current == null ? "" : (current.Note ?? "");
            hint.Visibility = body.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            int n = 0;
            body = ImageMark.Replace(body, "");
            for (int i = 0; i < body.Length; i++) {
                if (!Char.IsWhiteSpace(body[i]) && !Char.IsLowSurrogate(body[i])) n++;
            }
            count.Text = n.ToString(CultureInfo.InvariantCulture) + " 字";
        }

        private void OpenTypeMenu()
        {
            if (current == null) return;
            var menu = new ContextMenu { PlacementTarget = typeButton, Placement = PlacementMode.Bottom };
            AddTypeOption(menu, "普通待办", false);
            AddTypeOption(menu, "项目邮件", true);
            menu.IsOpen = true;
        }

        private void AddTypeOption(ContextMenu menu, string text, bool mail)
        {
            var item = new MenuItem { Header = text, IsCheckable = true, IsChecked = current.IsMail == mail };
            item.Click += delegate {
                if (current == null || current.IsMail == mail) return;
                current.IsMail = mail;
                RefreshStatus();
                changed(current);
            };
            menu.Items.Add(item);
        }

        private void ShowOriginalDetails()
        {
            if (current == null) return;
            var dialog = OriginalDetailsWindow(current);
            var owner = Window.GetWindow(this);
            if (owner != null) { dialog.Owner = owner; dialog.Icon = owner.Icon; }
            dialog.ShowDialog();
        }

        private Window OriginalDetailsWindow(Entry entry)
        {
            var dialog = new Window { Title = "原始详情", Width = 520, Height = 470,
                MinWidth = 340, MinHeight = 320, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Ui.Brush("#FFFFFF"), FontFamily = title.FontFamily, ShowInTaskbar = false };
            var layout = new Grid { Margin = new Thickness(24, 20, 24, 18) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var heading = Ui.Txt(entry.Title, 19, Ink, true);
            heading.TextTrimming = TextTrimming.CharacterEllipsis;
            heading.Margin = new Thickness(0, 0, 0, 12);
            layout.Children.Add(heading);
            var text = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Text = entry.TickTickDetails ?? "", FontSize = 14, Foreground = Ui.Brush(TextColor),
                Background = Ui.Brush("#F7F7F7"), BorderThickness = new Thickness(0), Padding = new Thickness(10) };
            AutomationProperties.SetName(text, "滴答清单原始详情，可选择并复制文字");
            Grid.SetRow(text, 1);
            layout.Children.Add(text);

            if (entry.TickTickAttachments != null && entry.TickTickAttachments.Length != 0) {
                var box = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
                box.Children.Add(Ui.Txt("附件", 13, Muted, true));
                var files = new StackPanel();
                foreach (var relative in entry.TickTickAttachments) {
                    string file = relative;
                    string[] parts = (file ?? "").Replace('\\', '/').Split('/');
                    string name = parts[parts.Length - 1];
                    if (String.IsNullOrWhiteSpace(name)) name = "附件";
                    var caption = Ui.Txt(name, 13, Green);
                    caption.TextTrimming = TextTrimming.CharacterEllipsis;
                    var button = Ui.Button(caption, delegate { LocateAttachment(dialog, file); }, "#FFFFFF", Green);
                    button.HorizontalContentAlignment = HorizontalAlignment.Left;
                    button.Padding = new Thickness(5, 3, 5, 3);
                    button.ToolTip = "在文件夹中显示「" + name + "」";
                    AutomationProperties.SetName(button, "在文件夹中显示「" + name + "」");
                    files.Children.Add(button);
                }
                box.Children.Add(new ScrollViewer { Content = files, MaxHeight = 95,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
                Grid.SetRow(box, 2);
                layout.Children.Add(box);
            }
            var close = Ui.Button("关闭", delegate { dialog.Close(); }, SoftGreen, Green);
            close.IsCancel = true;
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.Padding = new Thickness(16, 5, 16, 5);
            close.Margin = new Thickness(0, 12, 0, 0);
            Grid.SetRow(close, 3);
            layout.Children.Add(close);
            dialog.Content = layout;
            return dialog;
        }

        private static string AttachmentPath(string dataDirectory, string relative)
        {
            if (String.IsNullOrWhiteSpace(relative)) return null;
            string[] parts = relative.Replace('\\', '/').Split('/');
            if (parts.Length < 2 || !String.Equals(parts[0], "attachments", StringComparison.OrdinalIgnoreCase)) return null;
            try {
                string path = Path.Combine(Path.GetFullPath(dataDirectory), "attachments");
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
                char[] invalid = Path.GetInvalidFileNameChars();
                for (int i = 1; i < parts.Length; i++) {
                    var part = parts[i];
                    if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") || part.IndexOfAny(invalid) >= 0) return null;
                    path = Path.Combine(path, part);
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
                }
                return File.Exists(path) ? path : null;
            } catch (IOException) { return null; }
              catch (UnauthorizedAccessException) { return null; }
              catch (ArgumentException) { return null; }
              catch (NotSupportedException) { return null; }
        }

        private static void LocateAttachment(Window owner, string relative)
        {
            var path = AttachmentPath(Store.DefaultDirectory, relative);
            if (path == null) {
                MessageBox.Show(owner, "在本机附件目录中找不到这个文件。", "附件", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try {
                var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                Process.Start(new ProcessStartInfo(explorer, "/select,\"" + path + "\"") { UseShellExecute = false });
            } catch (Win32Exception) {
                MessageBox.Show(owner, "暂时无法打开文件资源管理器。", "附件", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        public void RefreshStatus()
        {
            if (current == null) return;
            detailsButton.Visibility = !String.IsNullOrWhiteSpace(current.TickTickDetails) ||
                (current.TickTickAttachments != null && current.TickTickAttachments.Length != 0) ? Visibility.Visible : Visibility.Collapsed;
            if (lastMail != current.IsMail) {
                var typeText = current.IsMail ? "项目邮件" : "普通待办";
                var chip = Label(current.IsMail ? "mail" : "inbox", typeText, 12, Muted);
                var arrow = new Border { Child = Ui.Icon("chevron", 10, Muted), Margin = new Thickness(6, 0, 0, 0) };
                chip.Children.Add(arrow);
                typeButton.Content = chip;
                AutomationProperties.SetName(typeButton, "待办类型，" + typeText);
                lastMail = current.IsMail;
            }
            var state = Beijing.State(current, DateTime.UtcNow);
            string key = ((int)state).ToString() + "/" + (current.ReminderUtc.HasValue ? current.ReminderUtc.Value.Ticks.ToString() : "");
            if (key == lastReminderKey) return;
            lastReminderKey = key;
            string text = "设置提醒", color = Green, background = SoftGreen, icon = "calendar";
            string tip = "按北京时间设置提醒";
            if (current.ReminderUtc.HasValue) {
                var time = Beijing.FromUtc(current.ReminderUtc.Value);
                text = time.ToString("M月d日 HH:mm", CultureInfo.InvariantCulture);
                tip = time.ToString("yyyy年M月d日 HH:mm", CultureInfo.InvariantCulture) + "（北京时间），点击修改提醒";
                if (state == AlertState.Today) {
                    text = "今天 " + time.ToString("HH:mm", CultureInfo.InvariantCulture);
                    icon = "bell"; color = "#4772FA"; background = "#EDF2FE";
                }
                if (current.Done) { color = Muted; background = Neutral; }
            }
            reminderButton.Content = Label(icon, text, 12, color);
            reminderButton.Background = Ui.Brush(background);
            reminderButton.ToolTip = tip;
            AutomationProperties.SetName(reminderButton, text + "，" + tip);
        }

        public void ShowSaved(bool saved)
        {
            saveText.Text = saved ? "已保存" : "待保存";
            saveDot.Background = Ui.Brush(saved ? "#6CC389" : "#F5A623");
        }
    }
}
