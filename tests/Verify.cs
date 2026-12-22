// SPDX-FileCopyrightText: 2026 lyhkevin
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace Shiye
{
    public static class Verify
    {
        static int assertions;

        static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            assertions++;
        }

        [STAThread]
        public static int Main()
        {
            try
            {
                TestBeijingClock();
                TestStore();
                TestInboxAndEditor();
                TestNoteEditing();
                TestDragOrder();
                TestCalendar();
                TestReminderForm();
                Console.WriteLine("PASS: " + assertions + " assertions");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }

        static void TestBeijingClock()
        {
            var date = new DateTime(2028, 1, 1);
            var utcStart = new DateTime(2027, 12, 31, 16, 0, 0, DateTimeKind.Utc);
            var mail = Entry.Create("回复邮件");
            mail.IsMail = true;
            mail.ReminderUtc = Beijing.ToUtc(date.AddHours(10).AddMinutes(45));
            Check(Beijing.ToUtc(date) == utcStart, "Beijing midnight must be 16:00 UTC on the previous date.");
            Check(Beijing.FromUtc(utcStart) == date, "Local calendar must roll over to the next year at Beijing midnight.");
            Check(Beijing.State(mail, utcStart.AddTicks(-1)) == AlertState.Scheduled, "Bell before Beijing midnight.");
            Check(Beijing.State(mail, utcStart) == AlertState.Today, "No bell at Beijing midnight.");
            Check(Beijing.State(mail, mail.ReminderUtc.Value) == AlertState.Today, "No bell at reminder time.");
            Check(Beijing.State(mail, utcStart.AddDays(1).AddTicks(-1)) == AlertState.Today, "Bell disappeared too early.");
            Check(Beijing.State(mail, utcStart.AddDays(1)) == AlertState.Scheduled, "Bell remained the next day.");
            mail.Done = true;
            Check(Beijing.State(mail, utcStart) == AlertState.None, "Completed item has an alert.");
            mail.Done = false;
            mail.ReminderUtc = null;
            Check(Beijing.State(mail, utcStart) == AlertState.None, "Cleared reminder still alerts.");
        }

        static void TestStore()
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "verify-data-" + Guid.NewGuid().ToString("N"));
            var store = new Store(path);
            Check(store.Load().Count == 0, "First launch must start with an empty task list.");
            var first = Entry.Create("项目 A \"原稿\"");
            first.Note = "第 1 行\r\n第 2 行：\\路径 & <标签> · 📝\t";
            first.IsMail = true;
            first.ReminderUtc = new DateTime(2028, 2, 28, 16, 5, 0, DateTimeKind.Utc).AddTicks(37);
            var second = Entry.Create("项目 B");
            second.Done = true;
            var list = new List<Entry> { second, first };
            store.Save(list);
            var read = new Store(path).Load();
            Check(read.Count == 2 && read[0].Id == second.Id && read[1].Id == first.Id, "Task order or ids changed after restart.");
            Check(read[0].Done && !read[0].ReminderUtc.HasValue && !read[0].IsMail, "Completion/empty reminder did not survive.");
            Check(read[1].Note == first.Note && read[1].Title == first.Title && read[1].IsMail, "Special characters or mail flag changed.");
            Check(read[1].ReminderUtc == first.ReminderUtc && read[1].ReminderUtc.Value.Kind == DateTimeKind.Utc, "UTC ticks/kind changed.");
            store.Save(new List<Entry>());
            Check(new Store(path).Load().Count == 0, "Empty list was reseeded after restart.");
            TestCompletionOrder(store);
        }

        static void TestCompletionOrder(Store store)
        {
            var tasks = Enumerable.Range(0, 55).Select(i => Entry.Create("任务" + i)).ToList();
            foreach (Entry e in tasks) e.Done = true;
            tasks[0].TickTickDetails = "完成（北京时间）　2021-09-07 05:01:00\r\n";
            tasks[2].TickTickDetails = "完成（北京时间）　2023-04-08 12:00:00";
            tasks[3].TickTickDetails = "更新（北京时间）　2024-05-01 11:00:00";
            tasks[4].Done = tasks[5].Done = false;
            store.Save(tasks);
            tasks = store.Load();
            Check(tasks[0].CompletedUtc == new DateTime(2021, 9, 6, 21, 1, 0, DateTimeKind.Utc)
                && tasks[0].ImportedCompletion && !tasks[3].CompletedUtc.HasValue, "Incorrect imported or unknown time.");
            tasks[4].ToggleDone();
            System.Threading.Thread.Sleep(25);
            tasks[5].ToggleDone();
            var firstTime = tasks[5].CompletedUtc;
            store.Save(tasks);
            tasks = store.Load();
            Check(tasks[5].CompletedUtc == firstTime && firstTime.Value.Kind == DateTimeKind.Utc, "Lost completion time on restart.");
            var inbox = new InboxView(tasks, e => { }, text => { }, e => e.ToggleDone());
            Func<Entry[]> visible = () => Elements<Border>(inbox).Where(r => r.Tag is Entry).Select(r => (Entry)r.Tag).ToArray();
            inbox.Refresh(tasks[0]);
            var expected = new[] { tasks[5], tasks[4] }.Concat(tasks.Where(e => !e.CompletedUtc.HasValue))
                .Concat(new[] { tasks[2], tasks[0] }).ToArray();
            Check(visible().SequenceEqual(expected.Take(50)), "Selected item changed first page order.");
            Click(Named<Button>(inbox, "显示更多已完成待办"));
            Check(visible().SequenceEqual(expected), "Incorrect order across pages.");
            tasks[0].ToggleDone();
            store.Save(tasks);
            tasks = store.Load();
            Check(!tasks[0].Done && !tasks[0].CompletedUtc.HasValue, "Reopening restored the imported date.");
            tasks[0].ToggleDone();
            store.Save(tasks);
            tasks = store.Load();
            Check(!tasks[0].ImportedCompletion && tasks[0].CompletedUtc > firstTime, "New completion must supersede the imported date.");
        }

        static IEnumerable<T> Elements<T>(DependencyObject node) where T : DependencyObject
        {
            var match = node as T;
            if (match != null) yield return match;
            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                var element = child as DependencyObject;
                if (element == null) continue;
                foreach (var descendant in Elements<T>(element)) yield return descendant;
            }
        }

        static T Named<T>(DependencyObject root, string name) where T : DependencyObject
        {
            var result = Elements<T>(root).FirstOrDefault(e => AutomationProperties.GetName(e) == name);
            if (result == null) throw new InvalidOperationException("Missing control " + name);
            return result;
        }

        static Button TextButton(DependencyObject view, string text)
        {
            return Elements<Button>(view).First(b => Elements<TextBlock>(b).Any(t => t.Text == text));
        }

        static void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
        }

        static void Layout(FrameworkElement view)
        {
            view.Measure(new Size(1100, 670));
            view.Arrange(new Rect(0, 0, 1100, 670));
        }

        static void TestDragOrder()
        {
            var tasks = "甲 乙 丙 丁".Split(' ').Select(Entry.Create).ToList();
            Entry a = tasks[0], b = tasks[1], c = tasks[2], d = tasks[3], saved = null;
            b.Done = true;
            var inbox = new InboxView(tasks, e => { }, text => { }, e => { }, e => saved = e);
            Layout(inbox);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            Action<Entry, double> drag = (entry, y) => {
                typeof(InboxView).GetField("held", flags).SetValue(inbox, Elements<Border>(inbox).First(row => row.Tag == entry));
                typeof(InboxView).GetField("dragging", flags).SetValue(inbox, true);
                typeof(InboxView).GetMethod("Place", flags).Invoke(inbox, new object[] { y });
                typeof(InboxView).GetMethod("EndDrag", flags).Invoke(inbox, null);
                inbox.UpdateLayout();
            };
            drag(d, 0);
            Check(tasks.SequenceEqual(new[] { d, b, a, c }) && saved == d, "Dragging a task to the top did not reorder pending tasks around the done one.");
            saved = null;
            drag(d, 70);
            Check(tasks.SequenceEqual(new[] { a, b, d, c }) && saved == d, "Dragging a task to the middle failed.");
            saved = null;
            drag(a, 10);
            Check(tasks.SequenceEqual(new[] { a, b, d, c }) && saved == null, "Dropping a task in place changed the list.");
            drag(a, 5000);
            Check(tasks.SequenceEqual(new[] { d, b, c, a }), "Dragging a task to the bottom failed.");
            Check(Elements<Border>(inbox).Where(row => row.Tag is Entry).All(row => row.Effect == null && !(row.RenderTransform is System.Windows.Media.TranslateTransform)), "Dragged rows stayed lifted or shifted.");

            tasks.Clear();
            tasks.AddRange(new[] { a, b, c, d });
            b.Done = false;
            b.ReminderUtc = DateTime.UtcNow;
            c.ReminderUtc = DateTime.UtcNow.AddDays(-3);
            d.ReminderUtc = DateTime.UtcNow.AddDays(3);
            inbox.Refresh(null);
            inbox.UpdateLayout();
            Func<string> shown = () => string.Concat(Elements<Border>(inbox).Where(row => row.Tag is Entry).Select(row => ((Entry)row.Tag).Title));
            Check(shown() == "乙丙甲丁" && tasks.SequenceEqual(new[] { a, b, c, d }), "Due tasks are not shown first or the saved order changed.");
            Check(Elements<Border>(inbox).Count(x => Convert.ToString(x.ToolTip).StartsWith("今日提醒")) == 1
                && Elements<Border>(inbox).Count(x => Convert.ToString(x.ToolTip).StartsWith("已过期")) == 1, "Due badges are missing.");
            drag(d, 0);
            Check(shown() == "乙丙丁甲" && tasks.SequenceEqual(new[] { d, b, c, a }), "A later task crossed into the due group.");
            drag(c, 0);
            Check(shown() == "丙乙丁甲" && tasks.SequenceEqual(new[] { d, c, b, a }), "Due tasks could not be reordered among themselves.");
            drag(b, 5000);
            Check(shown() == "丙乙丁甲" && tasks.SequenceEqual(new[] { d, c, b, a }), "A due task left the due group.");
        }

        static void TestInboxAndEditor()
        {
            var first = Entry.Create("项目 A");
            var second = Entry.Create("项目 B");
            var tasks = new List<Entry> { first, second };
            Entry lastChanged = null, selection = null, reminderTarget = null, deleted = null;
            var editor = new EditorView(e => lastChanged = e, e => reminderTarget = e,
                e => e.Done = !e.Done, e => deleted = e);
            var inbox = new InboxView(tasks, e => { selection = e; editor.Select(e); },
                text => tasks.Add(Entry.Create(text)), e => e.Done = !e.Done);
            Layout(inbox);
            Click(Named<Button>(inbox, first.Title));
            Layout(editor);
            Check(selection == first && lastChanged == null, "Selecting a row should open it without editing it.");
            var note = editor;
            var title = Named<TextBox>(editor, "任务标题");
            note.NoteText = "项目 A 第一行\r\n第二行";
            Check(lastChanged == first && first.Note == note.NoteText, "A note was not written synchronously.");
            Click(Named<Button>(inbox, second.Title));
            Check(note.NoteText == "" && lastChanged == first, "Switching to B dirtied a task or carried over A's note.");
            title.Text = "B 邮件";
            note.NoteText = "B 的独立笔记";
            Check(lastChanged == second && second.Title == "B 邮件" && second.Note == note.NoteText, "B edit was assigned to another task.");
            inbox.Refresh(second);
            Click(Named<Button>(inbox, first.Title));
            Check(note.NoteText == "项目 A 第一行\r\n第二行" && second.Note == "B 的独立笔记", "Note lost during rapid switching.");
            Click(TextButton(editor, "设置提醒"));
            Check(reminderTarget == first, "Editor opened reminder for a different item.");
            first.IsMail = true;
            first.ReminderUtc = Beijing.ToUtc(Beijing.Now.Date.AddHours(12));
            editor.RefreshStatus();
            Check(Elements<TextBlock>(editor).Any(t => t.Text == "项目邮件"), "Mail badge missing.");
            inbox.Refresh(first);
            Check(Elements<Border>(inbox).Any(b => Convert.ToString(b.ToolTip).StartsWith("今日提醒")), "Today reminder is not in today's inbox row.");
            Click(Named<Button>(inbox, "标记为完成：" + first.Title));
            inbox.Refresh(first);
            Check(first.Done && !Elements<Border>(inbox).Any(b => Convert.ToString(b.ToolTip).StartsWith("今日提醒")), "Completed reminder remains highlighted.");
            var addBox = Named<TextBox>(inbox, "添加待办");
            addBox.Text = "  新待办  ";
            Click(Named<Button>(inbox, "添加待办"));
            Check(tasks.Count == 3 && tasks[2].Title == "新待办" && addBox.Text == "", "Inbox add failed.");
            Click(Named<Button>(editor, "删除这条待办"));
            Check(deleted == first, "Delete command did not target selection.");
            editor.Select(null);
            Check(note.NoteText == "" && first.Note.Length != 0, "Clearing selection changed a note.");
        }

        static void TestNoteEditing()
        {
            const string path = "/data/team-docs/notes/weekly_report/example";
            var a = Entry.Create("A");
            var b = Entry.Create("B");
            a.Note = "位置：" + path;
            b.Note = "保留这条笔记";
            var editor = new EditorView(e => { }, e => { }, e => { }, e => { });
            Func<RichTextBox> box = () => Named<RichTextBox>(editor, "任务笔记内容");
            editor.Select(a);
            Layout(editor);
            var first = box();
            Check(!first.AutoWordSelection && !first.CanUndo, "Note should start with character selection and no undo.");
            var run = (Run)((Paragraph)first.Document.Blocks.FirstBlock).Inlines.FirstInline;
            first.Selection.Select(run.ContentStart.GetPositionAtOffset(3), run.ContentEnd);
            Check(first.Selection.Text == path, "Selection picked up the colon.");
            first.Selection.Text = "";
            editor.ShowSaved(true);
            Check(a.Note == "位置：" && first.CanUndo, "Deletion was not undoable after saving.");
            ApplicationCommands.Undo.Execute(null, first);
            Check(a.Note == "位置：" + path, "Undo did not restore a partial deletion.");
            first.SelectAll();
            first.Selection.Text = "";
            editor.Select(b);
            Layout(box());
            Check(!box().CanUndo && !box().CanRedo, "A history leaked into B.");
            box().AppendText("！");
            editor.Select(a);
            Layout(editor);
            ApplicationCommands.Undo.Execute(null, box());
            Check(a.Note == "位置：" + path && b.Note == "保留这条笔记！", "Undo after switching modified the wrong note.");
            editor.Select(b);
            ApplicationCommands.Undo.Execute(null, box());
            Check(b.Note == "保留这条笔记" && a.Note == "位置：" + path, "B did not keep its own undo history.");
            editor.Select(a);
            ApplicationCommands.Redo.Execute(null, box());
            Check(a.Note == "" && b.Note == "保留这条笔记", "Redo did not survive switching.");
        }

        static void TestCalendar()
        {
            var date = new DateTime(2028, 2, 29);
            var early = Entry.Create("当日邮件");
            var late = Entry.Create("晚间提醒");
            early.ReminderUtc = Beijing.ToUtc(date.AddMinutes(4));
            late.ReminderUtc = Beijing.ToUtc(date.AddHours(23));
            var items = new List<Entry> { late, early };
            string opened = null;
            DateTime newDay = DateTime.MinValue;
            var calendar = new CalendarView(items, date, id => opened = id, d => newDay = d);
            Layout(calendar);
            Check(calendar.SelectedDate == date, "Leap day not selected.");
            Named<Button>(calendar, "2028年2月29日，2项提醒");
            var agenda = Elements<Button>(calendar).Where(b => b.ToolTip as string == early.Title || b.ToolTip as string == late.Title).ToArray();
            Check(agenda.Length == 2 && (string)agenda[0].ToolTip == early.Title, "Agenda lost a task or sorted by input order.");
            Click(agenda[0]);
            Check(opened == early.Id, "Calendar opened the wrong task.");
            Click(TextButton(calendar, "添加待办"));
            Check(newDay == date, "Calendar add used host date.");
            early.Done = true;
            late.ReminderUtc = null;
            calendar.Refresh();
            Named<Button>(calendar, "2028年2月29日，0项提醒");
            Check(Elements<TextBlock>(calendar).Any(t => t.Text == "当天没有提醒"), "Completed and cleared tasks remain in agenda.");
            Click(Named<Button>(calendar, "上个月"));
            Click(Named<Button>(calendar, "上个月"));
            Check(calendar.SelectedDate == new DateTime(2027, 12, 29), "Previous month crosses year incorrectly.");
            Click(Named<Button>(calendar, "下个月"));
            Check(calendar.SelectedDate == new DateTime(2028, 1, 29), "Next month crosses year incorrectly.");
            Click(Named<Button>(calendar, "2028年1月1日，0项提醒"));
            Check(calendar.SelectedDate == new DateTime(2028, 1, 1), "Calendar cell selection failed.");
        }

        static void TestReminderForm()
        {
            var item = Entry.Create("项目邮件");
            item.IsMail = true;
            item.ReminderUtc = new DateTime(2027, 12, 31, 16, 5, 0, DateTimeKind.Utc);
            var form = new ReminderWindow(item, new DateTime(2030, 2, 1));
            var view = (FrameworkElement)form.Content;
            Layout(view);
            var date = Named<TextBox>(view, "日期");
            var time = Named<TextBox>(view, "时间（选填）");
            Check(date.Text == "2028-01-01" && time.Text == "00:05", "Reminder form reopened in host time zone.");
            date.Text = "2028-02-30";
            Click(TextButton(view, "保存提醒"));
            Check(Elements<TextBlock>(view).Any(t => t.Visibility == Visibility.Visible && t.Text.Contains("有效日期")), "Invalid date silently accepted.");
            date.Text = "2028-02-29";
            time.Text = "24:61";
            Click(TextButton(view, "保存提醒"));
            Check(Elements<TextBlock>(view).Any(t => t.Visibility == Visibility.Visible && t.Text.Contains("23:59")), "Invalid time silently accepted.");
        }
    }
}
