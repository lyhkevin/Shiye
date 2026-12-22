// SPDX-FileCopyrightText: 2026 lyhkevin
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Shiye
{
    public sealed class AppWindow : Window
    {
        private readonly Store store;
        private readonly List<Entry> items;
        private readonly InboxView inbox;
        private readonly EditorView editor;
        private readonly CalendarView calendar;
        private readonly Grid split = new Grid();
        private readonly DispatcherTimer saveTimer = new DispatcherTimer();
        private readonly DispatcherTimer clockTimer = new DispatcherTimer();
        private readonly TextBlock clock, clockDate;
        private readonly Button listTab, monthTab, maximize;
        private Entry current;
        private DateTime lastDate;
        private string listedTitle;
        private bool listedNote, listedMail, dirty, saveErrorShown;

        public AppWindow(Store store, List<Entry> items)
        {
            this.store = store;
            this.items = items;
            Title = "拾页清单 · Shiye Tasks";
            Icon = Ui.Logo();
            Language = XmlLanguage.GetLanguage("zh-CN");
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            FontSize = 14;
            Background = Ui.Brush("#FFFFFF");
            MinWidth = 795;
            MinHeight = 480;
            Width = Math.Min(1120, SystemParameters.WorkArea.Width);
            Height = Math.Min(720, SystemParameters.WorkArea.Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            WindowChrome.SetWindowChrome(this, new WindowChrome {
                CaptionHeight = 48, ResizeBorderThickness = new Thickness(5), GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            SourceInitialized += delegate { HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(CornerHit); };

            var shell = new Grid { Background = Ui.Brush("#FFFFFF") };
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
            shell.RowDefinitions.Add(new RowDefinition());
            Content = shell;
            Resources = Ui.Resources();
            var head = new Grid { Background = Ui.Brush("#FFFFFF"), Margin = new Thickness(22,0,5,0) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            shell.Children.Add(head);

            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new Image { Source = Icon, Width = 24, Height = 24 });
            var brandName = Ui.Txt("拾页清单", 16, "#1F1F1F", true);
            brandName.Margin = new Thickness(9,0,0,0);
            brand.Children.Add(brandName);
            head.Children.Add(brand);
            var nav = new StackPanel { Orientation = Orientation.Horizontal };
            listTab = Ui.Button(null, delegate { SwitchView(false); });
            monthTab = Ui.Button(null, delegate { SwitchView(true); });
            foreach (Button tab in new [] {listTab, monthTab}) {
                tab.Padding = new Thickness(12,4,12,4);
                WindowChrome.SetIsHitTestVisibleInChrome(tab, true);
                nav.Children.Add(tab);
            }
            var navBox = new Border { Background = Ui.Brush("#F3F3F3"), CornerRadius = new CornerRadius(7),
                Padding = new Thickness(2), Margin = new Thickness(22,0,0,0), VerticalAlignment = VerticalAlignment.Center, Child = nav };
            Grid.SetColumn(navBox, 1);
            head.Children.Add(navBox);
            var beijing = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            beijing.Children.Add(Ui.Icon("clock", 15, "#4772FA"));
            var zoneLabel = Ui.Txt("北京时间", 12, "#4772FA", true);
            zoneLabel.Margin = new Thickness(6,0,10,0);
            beijing.Children.Add(zoneLabel);
            clockDate = Ui.Txt("", 13, "#3D3D3D");
            clockDate.Margin = new Thickness(0,0,10,0);
            beijing.Children.Add(clockDate);
            clock = Ui.Txt("", 19, "#4772FA", true);
            clock.MinWidth = 80;
            beijing.Children.Add(clock);
            var clockBox = new Border { Background = Ui.Brush("#EDF2FE"), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(11,3,8,4), Margin = new Thickness(0,0,12,0), VerticalAlignment = VerticalAlignment.Center, Child = beijing };
            Grid.SetColumn(clockBox,3);
            head.Children.Add(clockBox);

            var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var sep = Ui.Line(true);
            sep.Height = 19;
            sep.Margin = new Thickness(0,0,8,0);
            controls.Children.Add(sep);
            controls.Children.Add(CaptionButton("min","最小化",delegate { WindowState = WindowState.Minimized; }));
            maximize = CaptionButton("max","最大化",delegate {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; });
            controls.Children.Add(maximize);
            controls.Children.Add(CaptionButton("close","关闭",Close));
            Grid.SetColumn(controls,4);
            head.Children.Add(controls);
            StateChanged += delegate {
                bool big = WindowState == WindowState.Maximized;
                maximize.Content = Ui.Icon(big ? "restore" : "max", 14, "#707070");
                maximize.ToolTip = big ? "还原" : "最大化";
                AutomationProperties.SetName(maximize, (string)maximize.ToolTip);
                shell.Margin = big ? new Thickness(7) : new Thickness(0);
            };
            var rule = Ui.Line();
            Grid.SetRow(rule,1);
            shell.Children.Add(rule);
            var body = new Grid();
            Grid.SetRow(body,2);
            shell.Children.Add(body);
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(51,GridUnitType.Star) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(49,GridUnitType.Star) });
            body.Children.Add(split);
            inbox = new InboxView(items, Select, Add, Toggle, Renamed);
            split.Children.Add(inbox);
            var divider = Ui.Line(true);
            Grid.SetColumn(divider,1);
            split.Children.Add(divider);
            editor = new EditorView(Edited, SetReminder, Toggle, Delete);
            Grid.SetColumn(editor,2);
            split.Children.Add(editor);
            calendar = new CalendarView(items, Beijing.Now.Date, OpenTask, AddForDate);
            body.Children.Add(calendar);
            SwitchView(false);
            Select(items.FirstOrDefault(i => !i.Done) ?? items.FirstOrDefault());
            saveTimer.Interval = TimeSpan.FromMilliseconds(450);
            saveTimer.Tick += delegate { Flush(); };
            clockTimer.Interval = TimeSpan.FromMilliseconds(200);
            clockTimer.Tick += delegate { UpdateClock(); };
            UpdateClock();
            clockTimer.Start();
            Activated += delegate { UpdateClock(); };
            Closing += ClosingWindow;
            Closed += delegate { clockTimer.Stop(); saveTimer.Stop(); };
        }

        private IntPtr CornerHit(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != 0x84 || WindowState != WindowState.Normal) return IntPtr.Zero;
            long xy = lParam.ToInt64();
            Point p = PointFromScreen(new Point((short)(xy & 0xFFFF), (short)((xy >> 16) & 0xFFFF)));
            bool left = p.X < 12, right = p.X >= ActualWidth - 12, top = p.Y < 12, bottom = p.Y >= ActualHeight - 12;
            if (!(left || right) || !(top || bottom)) return IntPtr.Zero;
            handled = true;
            return (IntPtr)(top ? (left ? 13 : 14) : (left ? 16 : 17));
        }

        private static Button CaptionButton(string icon, string label, Action action)
        {
            var button = Ui.Button(Ui.Icon(icon,14,"#707070"), action);
            button.Width = 33;
            button.Height = 30;
            button.Padding = new Thickness(0);
            button.ToolTip = label;
            AutomationProperties.SetName(button,label);
            WindowChrome.SetIsHitTestVisibleInChrome(button,true);
            return button;
        }

        private static void PaintTab(Button tab, string icon, string text, bool active)
        {
            var stack = new StackPanel { Orientation = Orientation.Horizontal };
            string color = active ? "#4772FA" : "#757575";
            stack.Children.Add(Ui.Icon(icon,15,color));
            var label = Ui.Txt(text,13,color,active);
            label.Margin = new Thickness(6,0,0,0);
            stack.Children.Add(label);
            tab.Content = stack;
            tab.Background = Ui.Brush(active ? "#FFFFFF" : "#00000000");
            AutomationProperties.SetName(tab,text);
        }

        private void SwitchView(bool month)
        {
            split.Visibility = month ? Visibility.Collapsed : Visibility.Visible;
            calendar.Visibility = month ? Visibility.Visible : Visibility.Collapsed;
            PaintTab(listTab,"list","清单",!month);
            PaintTab(monthTab,"calendar","日历",month);
            if (month) calendar.Refresh();
        }

        private void UpdateClock()
        {
            var now = Beijing.Now;
            string displayed = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            if (clock.Text != displayed) clock.Text = displayed;
            if (lastDate == now.Date) return;
            lastDate = now.Date;
            clockDate.Text = now.ToString("M月d日 ddd", CultureInfo.GetCultureInfo("zh-CN"));
            RefreshItems();
        }

        private void Select(Entry item)
        {
            current = item;
            editor.Select(item);
            editor.ShowSaved(!dirty);
            RefreshItems();
        }

        private void RefreshItems()
        {
            inbox.Refresh(current);
            editor.RefreshStatus();
            if (calendar.Visibility == Visibility.Visible) calendar.Refresh();
            if (current == null) return;
            listedTitle = current.Title;
            listedNote = !String.IsNullOrEmpty(current.Note);
            listedMail = current.IsMail;
        }

        private void Add(string title)
        {
            var item = Entry.Create(title);
            items.Add(item);
            Select(item);
            QueueSave();
        }

        private void OpenTask(string id)
        {
            var item = items.FirstOrDefault(i => i.Id == id);
            if (item == null) return;
            SwitchView(false);
            Select(item);
        }

        private void AddForDate(DateTime day)
        {
            var item = Entry.Create("新待办");
            item.ReminderUtc = Beijing.ToUtc(day.Date.AddHours(9));
            items.Add(item);
            OpenTask(item.Id);
            editor.FocusTitle();
            QueueSave();
        }

        private void Edited(Entry item)
        {
            if (listedTitle != item.Title || listedNote != !String.IsNullOrEmpty(item.Note) || listedMail != item.IsMail)
                RefreshItems();
            QueueSave();
        }

        private void Renamed(Entry item)
        {
            editor.RefreshTitle();
            Edited(item);
        }

        private void SetReminder(Entry item)
        {
            var dialog = new ReminderWindow(item, Beijing.Now.Date) { Owner = this, Icon = Icon };
            if (dialog.ShowDialog() != true) return;
            item.ReminderUtc = dialog.Cleared ? null : dialog.ResultUtc;
            RefreshItems();
            QueueSave();
        }

        private void Toggle(Entry item)
        {
            item.ToggleDone();
            if (item == current && item.Done)
                Select(items.FirstOrDefault(i => !i.Done) ?? item);
            else RefreshItems();
            QueueSave();
        }

        private void Delete(Entry item)
        {
            if (MessageBox.Show(this, "删除「" + item.Title + "」及其笔记？", "删除待办",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            int index = items.IndexOf(item);
            items.Remove(item);
            Select(items.Skip(index).FirstOrDefault(i => !i.Done) ?? items.FirstOrDefault(i => !i.Done) ?? items.FirstOrDefault());
            QueueSave();
        }

        private void QueueSave()
        {
            dirty = true;
            saveTimer.Stop();
            editor.ShowSaved(false);
            saveTimer.Start();
        }

        private bool Flush()
        {
            saveTimer.Stop();
            if (!dirty) return true;
            try {
                store.Save(items);
                dirty = false;
                saveErrorShown = false;
                editor.ShowSaved(true);
                return true;
            } catch (Exception ex) {
                if (!saveErrorShown) {
                    saveErrorShown = true;
                    MessageBox.Show(this, "无法保存本次修改。请检查数据目录的空间和写入权限。\n\n" + ex.Message, "保存待办", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                return false;
            }
        }

        private void ClosingWindow(object sender, CancelEventArgs args)
        {
            saveErrorShown = false;
            args.Cancel = !Flush();
        }
    }

    public static class Program
    {
        [STAThread]
        public static int Main()
        {
            bool created;
            using (var single = new Mutex(true, @"Local\ShiyeTasksDesktop", out created)) {
                if (!created) {
                    MessageBox.Show("拾页清单已打开，可从任务栏切换到应用。", "拾页清单", MessageBoxButton.OK, MessageBoxImage.Information);
                    return 0;
                }
                try {
                    var store = new Store(Store.DefaultDirectory);
                    var app = new Application();
                    return app.Run(new AppWindow(store, store.Load()));
                } catch (Exception ex) {
                    MessageBox.Show(ex.Message, "拾页清单无法启动", MessageBoxButton.OK, MessageBoxImage.Error);
                    return 1;
                } finally { single.ReleaseMutex(); }
            }
        }
    }
}
