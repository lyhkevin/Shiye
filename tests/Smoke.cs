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
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shiye
{
    public static class Smoke
    {
        static readonly string work = AppDomain.CurrentDomain.BaseDirectory;
        static int passed;

        [STAThread]
        public static int Main()
        {
            try
            {
                Run();
                Console.WriteLine("PASS: " + passed + " integration assertions; list, calendar and reminder rendered.");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }

        static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            passed++;
        }

        static IEnumerable<T> Children<T>(DependencyObject node) where T : DependencyObject
        {
            var value = node as T;
            if (value != null) yield return value;
            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                var element = child as DependencyObject;
                if (element != null)
                    foreach (var nested in Children<T>(element)) yield return nested;
            }
        }

        static T Named<T>(DependencyObject root, string name) where T : DependencyObject
        {
            return Children<T>(root).First(t => AutomationProperties.GetName(t) == name);
        }

        static void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
        }

        static void Render(FrameworkElement view, string name, int width, int height)
        {
            view.Measure(new Size(width, height));
            view.Arrange(new Rect(0, 0, width, height));
            view.UpdateLayout();
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var output = File.Create(Path.Combine(work, name + "-preview.png")))
                encoder.Save(output);
        }

        static void PumpDispatcher()
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Background);
            timer.Interval = TimeSpan.FromMilliseconds(800);
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        static void Run()
        {
            var today = Beijing.Now.Date;
            var store = new Store(Path.Combine(work, "smoke-data-" + Guid.NewGuid().ToString("N")));
            var mail = Entry.Create("回复项目进展邮件");
            mail.IsMail = true;
            mail.ReminderUtc = Beijing.ToUtc(today.AddHours(16));
            mail.Note = "本周进展\r\n整理更新后的表格，发给项目组。\r\n\r\n待确认\r\n约定下次讨论时间。";
            var review = Entry.Create("校对周报");
            review.ReminderUtc = Beijing.ToUtc(today.AddDays(1).AddHours(9));
            review.Note = "核对日期和页码。";
            var done = Entry.Create("归档会议记录");
            done.ToggleDone();
            var items = new List<Entry> { mail, review, Entry.Create("整理书签"), Entry.Create("预约会议室"), done };
            store.Save(items);
            var window = new AppWindow(store, items);
            var shell = (FrameworkElement)window.Content;
            var editor = Children<EditorView>(shell).Single();
            var inbox = Children<InboxView>(shell).Single();
            var calendar = Children<CalendarView>(shell).Single();
            Render(shell, "list", 1120, 680);
            Click(Named<Button>(shell, "日历"));
            Assert(calendar.Visibility == Visibility.Visible && calendar.SelectedDate == today, "Calendar tab did not activate.");
            Render(shell, "calendar", 1120, 680);
            var dialog = new ReminderWindow(mail, today);
            var dialogContent = (FrameworkElement)dialog.Content;
            dialog.Content = null;
            var frame = new Border { Background = Brushes.White, Child = dialogContent };
            TextElement.SetFontFamily(frame, dialog.FontFamily);
            frame.Measure(new Size(416, Double.PositiveInfinity));
            Render(frame, "reminder", 416, (int)Math.Ceiling(frame.DesiredSize.Height));

            Click(Named<Button>(shell, "清单"));
            var title = Named<TextBox>(editor, "任务标题");
            var note = editor;
            var box = Named<TextBox>(inbox, "添加待办");
            box.Text = "独立测试邮件";
            Click(Named<Button>(inbox, "添加待办"));
            Assert(title.Text == "独立测试邮件" && note.NoteText == "", "Inbox addition did not select new entry.");
            const string firstNote = "独立邮件正文\r\n第二行包含 & <草稿>。";
            note.NoteText = firstNote;
            Click(Named<Button>(inbox, review.Title));
            Assert(note.NoteText == review.Note, "Switch to existing entry did not load its note.");
            Click(Named<Button>(inbox, "独立测试邮件"));
            Assert(note.NoteText == firstNote, "Note lost on immediate switch.");
            Assert(Children<TextBlock>(editor).Any(t => t.Text == "待保存"), "Edited text did not mark pending save.");
            PumpDispatcher();
            Assert(Children<TextBlock>(editor).Any(t => t.Text == "已保存"), "Debounced save did not update status.");
            Assert(store.Load().Single(t => t.Title == "独立测试邮件").Note == firstNote, "Debounced save failed to write edited item.");

            Click(Named<Button>(shell, "日历"));
            DateTime addDate = today.AddDays(1);
            if (addDate.Month != today.Month) Click(Named<Button>(calendar, "下个月"));
            string dayLabel = addDate.ToString("yyyy年M月d日") + "，1项提醒";
            Click(Named<Button>(calendar, dayLabel));
            var addForDate = Children<Button>(calendar).First(b => Children<TextBlock>(b).Any(t => t.Text == "添加待办"));
            Click(addForDate);
            Assert(calendar.Visibility == Visibility.Collapsed && title.Text == "新待办", "Calendar addition did not return to editor.");
            title.Text = "按日期创建的待办";
            const string secondNote = "校对附件和邮件日期\r\n关闭前的最后一行。";
            note.NoteText = secondNote;
            var calendarEntry = items.Single(t => t.Title == title.Text);
            Assert(calendarEntry.ReminderUtc == Beijing.ToUtc(addDate.AddHours(9)), "Calendar addition chose the wrong date.");
            Assert(store.Load().All(t => t.Title != calendarEntry.Title), "Fixture expected save to still be pending.");
            Click(Named<Button>(shell, "关闭"));
            var saved = store.Load();
            Assert(saved.Count == 7, "Immediate close did not save all entries.");
            Assert(saved.Single(t => t.Title == "独立测试邮件").Note == firstNote, "First entry corrupted after close.");
            var secondSaved = saved.Single(t => t.Id == calendarEntry.Id);
            Assert(secondSaved.Title == calendarEntry.Title && secondSaved.Note == secondNote &&
                secondSaved.ReminderUtc == calendarEntry.ReminderUtc, "Closing did not flush pending edits and date.");
        }
    }
}
