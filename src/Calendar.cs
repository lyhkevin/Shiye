// SPDX-FileCopyrightText: 2026 lyhkevin
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Shiye
{
    public class CalendarView : Grid
    {
        const string Ink = "#1F1F1F";
        const string Muted = "#757575";
        const string Green = "#4772FA";
        const string Rule = "#EFEFEF";
        readonly IList<Entry> items;
        readonly Action<string> openTask;
        readonly Action<DateTime> newForDate;
        readonly TextBlock monthLabel, agendaDate, agendaCount;
        readonly Grid days = new Grid();
        readonly StackPanel agenda = new StackPanel();
        readonly Button back, forward;
        public DateTime SelectedDate { get; private set; }

        public CalendarView(IList<Entry> items, DateTime initialBeijingDate, Action<string> openTask, Action<DateTime> newForDate)
        {
            this.items = items;
            this.openTask = openTask;
            this.newForDate = newForDate;
            SelectedDate = initialBeijingDate.Date;
            Background = Ui.Brush("#FFFFFF");
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32, GridUnitType.Star) });
            var calendar = new Grid { Margin = new Thickness(20, 18, 20, 20) };
            calendar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            calendar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            calendar.RowDefinitions.Add(new RowDefinition());
            Children.Add(calendar);

            var heading = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 14) };
            var navigation = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(navigation, Dock.Right);
            heading.Children.Add(navigation);
            back = Arrow("left", "上个月", -1);
            forward = Arrow("right", "下个月", 1);
            navigation.Children.Add(back);
            navigation.Children.Add(forward);
            var today = Ui.Button(Ui.Txt("今天", 13, Green), delegate { Select(Beijing.Now.Date); }, "#EDF2FE");
            today.Padding = new Thickness(13, 5, 13, 5);
            today.Margin = new Thickness(8, 0, 0, 0);
            navigation.Children.Add(today);
            monthLabel = Ui.Txt("", 20, Ink, true);
            monthLabel.VerticalAlignment = VerticalAlignment.Center;
            heading.Children.Add(monthLabel);
            calendar.Children.Add(heading);

            var week = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, 0, 9) };
            foreach (string label in new [] { "周一", "周二", "周三", "周四", "周五", "周六", "周日" })
            {
                var caption = Ui.Txt(label, 12, Muted);
                caption.Margin = new Thickness(8, 0, 0, 0);
                week.Children.Add(caption);
            }
            Grid.SetRow(week, 1);
            calendar.Children.Add(week);
            for (int i = 0; i < 7; i++) days.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 6; i++) days.RowDefinitions.Add(new RowDefinition());
            var gridFrame = new Border { BorderBrush = Ui.Brush(Rule), BorderThickness = new Thickness(1, 1, 0, 0), Child = days };
            Grid.SetRow(gridFrame, 2);
            calendar.Children.Add(gridFrame);
            var rule = Ui.Line(true);
            Grid.SetColumn(rule, 1);
            Children.Add(rule);

            var details = new Grid { Margin = new Thickness(24, 22, 24, 20) };
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            details.RowDefinitions.Add(new RowDefinition());
            Grid.SetColumn(details, 2);
            Children.Add(details);
            var agendaHeading = new DockPanel { LastChildFill = true };
            agendaCount = Ui.Txt("", 12, Muted);
            agendaCount.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(agendaCount, Dock.Right);
            agendaHeading.Children.Add(agendaCount);
            agendaHeading.Children.Add(Ui.Txt("当日提醒", 13, Muted));
            details.Children.Add(agendaHeading);
            agendaDate = Ui.Txt("", 18, Ink, true);
            agendaDate.Margin = new Thickness(0, 6, 0, 14);
            agendaDate.TextWrapping = TextWrapping.Wrap;
            Grid.SetRow(agendaDate, 1);
            details.Children.Add(agendaDate);
            var addLabel = new StackPanel { Orientation = Orientation.Horizontal };
            addLabel.Children.Add(Ui.Icon("plus", 14, Green));
            var addText = Ui.Txt("添加待办", 13, Green);
            addText.Margin = new Thickness(6, 0, 0, 0);
            addLabel.Children.Add(addText);
            var add = Ui.Button(addLabel, delegate { newForDate(SelectedDate); }, "#EDF2FE");
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Padding = new Thickness(12, 7, 12, 7);
            add.Margin = new Thickness(0, 0, 0, 18);
            Grid.SetRow(add, 2);
            details.Children.Add(add);
            var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = agenda };
            Grid.SetRow(scroller, 3);
            details.Children.Add(scroller);
            Refresh();
        }

        Button Arrow(string icon, string label, int offset)
        {
            var button = Ui.Button(Ui.Icon(icon, 15, Muted), delegate
            {
                Select(SelectedDate.AddMonths(offset));
            }, "#F3F3F3");
            button.Padding = new Thickness(8, 6, 8, 6);
            button.Margin = new Thickness(3, 0, 0, 0);
            button.ToolTip = label;
            AutomationProperties.SetName(button, label);
            return button;
        }

        void Select(DateTime date)
        {
            SelectedDate = date.Date;
            Refresh();
        }

        public void Refresh()
        {
            var month = new DateTime(SelectedDate.Year, SelectedDate.Month, 1);
            var now = DateTime.UtcNow;
            var today = Beijing.FromUtc(now).Date;
            monthLabel.Text = month.ToString("yyyy年M月");
            back.IsEnabled = month > DateTime.MinValue.Date;
            forward.IsEnabled = month.Year < 9999 || month.Month < 12;
            var byDate = items.Where(i => !i.Done && i.ReminderUtc.HasValue)
                .OrderBy(i => i.ReminderUtc.Value)
                .ToLookup(i => Beijing.FromUtc(i.ReminderUtc.Value).Date);
            days.Children.Clear();
            int offset = ((int)month.DayOfWeek + 6) % 7;
            int maxOffset = (DateTime.MaxValue.Date - month).Days;
            for (int index = 0; index < 42; index++)
            {
                int dayOffset = index - offset;
                if (dayOffset > maxOffset) continue;
                DateTime date = month.AddDays(dayOffset);
                var entries = byDate[date];
                int count = entries.Count();
                bool selected = date == SelectedDate;
                bool inMonth = date.Month == month.Month;
                string cellColor = selected ? "#F3F6FF" : inMonth ? "#FFFFFF" : "#FAFAFA";
                var content = new StackPanel();
                var number = Ui.Txt(date.Day.ToString(), 13, date == today ? "#FFFFFF" : selected ? Green : inMonth ? Ink : "#B8B8B8", selected || date == today);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                number.VerticalAlignment = VerticalAlignment.Center;
                var circle = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Child = number, HorizontalAlignment = HorizontalAlignment.Left };
                if (date == today) circle.Background = Ui.Brush(Green);
                content.Children.Add(circle);
                if (count > 0)
                {
                    var chipText = Ui.Txt(entries.First().Title, 11, date < today ? "#757575" : "#3D5FD9");
                    chipText.TextTrimming = TextTrimming.CharacterEllipsis;
                    content.Children.Add(new Border { Background = Ui.Brush(date < today ? "#F0F0F0" : "#E0E8FE"), CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(5, 1, 5, 2), Margin = new Thickness(1, 3, 1, 0), Child = chipText });
                    if (count > 1)
                    {
                        var extra = Ui.Txt("+" + (count - 1), 11, Muted);
                        extra.Margin = new Thickness(6, 2, 0, 0);
                        content.Children.Add(extra);
                    }
                }
                var cell = Ui.Button(content, delegate { Select(date); }, cellColor);
                cell.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                cell.VerticalContentAlignment = VerticalAlignment.Top;
                cell.Padding = new Thickness(3);
                cell.MinHeight = 0;
                cell.MinWidth = 0;
                AutomationProperties.SetName(cell, date.ToString("yyyy年M月d日") + "，" + count + "项提醒");
                var border = new Border { Background = Ui.Brush(cellColor), BorderBrush = Ui.Brush(Rule), BorderThickness = new Thickness(0, 0, 1, 1), Child = cell, ClipToBounds = true };
                Grid.SetRow(border, index / 7);
                Grid.SetColumn(border, index % 7);
                days.Children.Add(border);
            }

            var selectedEntries = byDate[SelectedDate];
            agendaDate.Text = SelectedDate.ToString("M月d日 · dddd", CultureInfo.GetCultureInfo("zh-CN"));
            agendaCount.Text = selectedEntries.Count() + " 项";
            agenda.Children.Clear();
            if (!selectedEntries.Any())
            {
                var blank = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 46, 0, 12) };
                blank.Children.Add(Ui.Icon("calendar", 27, "#C2C2C2"));
                var message = Ui.Txt("当天没有提醒", 14, Muted);
                message.Margin = new Thickness(0, 12, 0, 0);
                blank.Children.Add(message);
                agenda.Children.Add(blank);
                return;
            }
            foreach (Entry item in selectedEntries)
            {
                var state = Beijing.State(item, now);
                string color = state == AlertState.Today ? "#4772FA" : Green;
                var texts = new StackPanel();
                var timeLine = new StackPanel { Orientation = Orientation.Horizontal };
                timeLine.Children.Add(Ui.Icon(state == AlertState.Today ? "bell" : "clock", 13, color));
                var time = Ui.Txt(Beijing.FromUtc(item.ReminderUtc.Value).ToString("HH:mm") + (state == AlertState.Today ? "  ·  今日提醒" : ""), 12, color, true);
                time.Margin = new Thickness(6, 0, 0, 0);
                timeLine.Children.Add(time);
                texts.Children.Add(timeLine);
                var title = Ui.Txt(item.Title, 15, Ink);
                title.TextTrimming = TextTrimming.CharacterEllipsis;
                title.Margin = new Thickness(0, 6, 0, 0);
                texts.Children.Add(title);
                var taskButton = Ui.Button(texts, delegate { openTask(item.Id); });
                taskButton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                taskButton.Padding = new Thickness(2, 12, 8, 12);
                taskButton.ToolTip = item.Title;
                agenda.Children.Add(taskButton);
                agenda.Children.Add(Ui.Line());
            }
        }
    }

    public class ReminderWindow : Window
    {
        const string Ink = "#1F1F1F";
        const string Green = "#4772FA";
        readonly TextBox dateInput = new TextBox();
        readonly TextBox timeInput = new TextBox();
        readonly TextBlock error;
        readonly CultureInfo invariant = CultureInfo.InvariantCulture;
        public bool Cleared { get; private set; }
        public DateTime? ResultUtc { get; private set; }

        public ReminderWindow(Entry item, DateTime initialBeijingDate)
        {
            Title = "设置提醒";
            Language = XmlLanguage.GetLanguage("zh-CN");
            FontFamily = new FontFamily("Microsoft YaHei UI");
            Background = Ui.Brush("#FFFFFF");
            Width = 416;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            var now = Beijing.Now;
            var initial = item.ReminderUtc.HasValue ? Beijing.FromUtc(item.ReminderUtc.Value)
                : initialBeijingDate.Date == now.Date ? now : initialBeijingDate.Date.AddHours(9);
            dateInput.Text = initial.ToString("yyyy-MM-dd", invariant);
            timeInput.Text = initial.ToString("HH:mm", invariant);
            var panel = new StackPanel { Margin = new Thickness(26, 24, 26, 24) };
            var heading = new StackPanel { Orientation = Orientation.Horizontal };
            var badge = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(10), Background = Ui.Brush("#EDF2FE"), Child = Ui.Icon("calendar", 19, Green) };
            heading.Children.Add(badge);
            var label = Ui.Txt("日期与提醒", 21, Ink, true);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(10, 0, 0, 0);
            heading.Children.Add(label);
            panel.Children.Add(heading);
            var title = Ui.Txt(item.Title, 13, "#757575");
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.ToolTip = item.Title;
            title.Margin = new Thickness(0, 12, 0, 23);
            panel.Children.Add(title);
            var fields = new Grid();
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60, GridUnitType.Star) });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40, GridUnitType.Star) });
            var left = Field("日期", dateInput);
            var right = Field("时间（选填）", timeInput);
            timeInput.ToolTip = "使用 24 小时制，留空按 00:00 保存";
            left.Margin = new Thickness(0, 0, 12, 0);
            fields.Children.Add(left);
            Grid.SetColumn(right, 1);
            fields.Children.Add(right);
            var dateFrame = (Border)left.Children[1];
            var dateBody = (DockPanel)dateFrame.Child;
            var calendar = new System.Windows.Controls.Calendar { FirstDayOfWeek = DayOfWeek.Monday, SelectionMode = CalendarSelectionMode.SingleDate, Language = Language };
            var popup = new Popup { Placement = PlacementMode.Bottom, PlacementTarget = dateFrame, StaysOpen = false, Child = calendar };
            var picker = Ui.Button(Ui.Icon("calendar", 16, Green), delegate
            {
                DateTime value;
                if (!ReadDate(out value)) value = initial.Date;
                calendar.SelectedDate = value;
                calendar.DisplayDate = value;
                calendar.DisplayMode = CalendarMode.Month;
                popup.IsOpen = true;
            });
            picker.Padding = new Thickness(5, 4, 5, 4);
            picker.ToolTip = "从日历选择日期";
            AutomationProperties.SetName(picker, "从日历选择日期");
            DockPanel.SetDock(picker, Dock.Right);
            dateBody.Children.Insert(0, picker);
            calendar.SelectedDatesChanged += delegate
            {
                if (!popup.IsOpen || !calendar.SelectedDate.HasValue) return;
                dateInput.Text = calendar.SelectedDate.Value.ToString("yyyy-MM-dd", invariant);
                popup.IsOpen = false;
                timeInput.Focus();
                timeInput.SelectAll();
            };
            panel.Children.Add(fields);
            var zone = Ui.Txt("按北京时间（UTC+8），事件当天在清单显示铃铛。", 12, "#757575");
            zone.TextWrapping = TextWrapping.Wrap;
            zone.Margin = new Thickness(0, 12, 0, 0);
            panel.Children.Add(zone);
            error = Ui.Txt("", 12, "#D64545");
            error.TextWrapping = TextWrapping.Wrap;
            error.Margin = new Thickness(0, 8, 0, 0);
            error.Visibility = Visibility.Collapsed;
            panel.Children.Add(error);
            var actions = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 23, 0, 0) };
            if (item.ReminderUtc.HasValue)
            {
                var clear = Ui.Button(Ui.Txt("清除提醒", 13, "#D64545"), delegate { Cleared = true; DialogResult = true; });
                clear.Padding = new Thickness(4, 7, 4, 7);
                actions.Children.Add(clear);
            }
            var save = Ui.Button(Ui.Txt("保存提醒", 13, "#FFFFFF", true), Save, Green);
            save.IsDefault = true;
            save.Padding = new Thickness(14, 8, 14, 8);
            DockPanel.SetDock(save, Dock.Right);
            actions.Children.Add(save);
            var cancel = Ui.Button(Ui.Txt("取消", 13, Ink), delegate { DialogResult = false; }, "#F3F3F3");
            cancel.IsCancel = true;
            cancel.Padding = new Thickness(12, 8, 12, 8);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(cancel, Dock.Right);
            actions.Children.Add(cancel);
            panel.Children.Add(actions);
            Content = panel;
        }

        static StackPanel Field(string caption, TextBox input)
        {
            var field = new StackPanel();
            var label = Ui.Txt(caption, 12, Ink, true);
            label.Margin = new Thickness(0, 0, 0, 7);
            field.Children.Add(label);
            input.BorderThickness = new Thickness(0);
            input.Background = Brushes.Transparent;
            input.Foreground = Ui.Brush(Ink);
            input.VerticalContentAlignment = VerticalAlignment.Center;
            input.Padding = new Thickness(4, 2, 0, 2);
            input.FontSize = 15;
            AutomationProperties.SetName(input, caption);
            var body = new DockPanel();
            body.Children.Add(input);
            field.Children.Add(new Border { BorderBrush = Ui.Brush("#DEDEDE"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(5, 4, 5, 4), MinHeight = 38, Child = body });
            return field;
        }

        bool ReadDate(out DateTime date)
        {
            return DateTime.TryParseExact(dateInput.Text.Trim(), "yyyy-M-d", invariant, DateTimeStyles.None, out date);
        }

        void Save()
        {
            DateTime date, time;
            if (!ReadDate(out date))
            {
                Invalid(dateInput, "请输入有效日期，格式为 YYYY-MM-DD。");
                return;
            }
            string timeText = timeInput.Text.Trim().Replace('：', ':');
            if (!DateTime.TryParseExact(timeText.Length == 0 ? "00:00" : timeText, new [] { "H:mm", "HH:mm" }, invariant, DateTimeStyles.None, out time))
            {
                Invalid(timeInput, "请输入 00:00 至 23:59 范围内的时间。");
                return;
            }
            var timestamp = date.Add(time.TimeOfDay);
            if (timestamp.Ticks < TimeSpan.FromHours(8).Ticks)
            {
                Invalid(dateInput, "此日期和时间超出了可保存的范围。");
                return;
            }
            ResultUtc = Beijing.ToUtc(timestamp);
            DialogResult = true;
        }

        void Invalid(TextBox input, string reason)
        {
            error.Text = reason;
            error.Visibility = Visibility.Visible;
            input.Focus();
            input.SelectAll();
        }
    }
}
