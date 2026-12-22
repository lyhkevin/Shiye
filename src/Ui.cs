// SPDX-FileCopyrightText: 2026 lyhkevin
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Shiye
{
    public static class Ui
    {
        private static readonly Dictionary<string, SolidColorBrush> colors = new Dictionary<string, SolidColorBrush>();
        private static readonly Dictionary<string, string> paths = new Dictionary<string, string> {
            {"calendar","M5,5 H19 Q21,5 21,7 V19 Q21,21 19,21 H5 Q3,21 3,19 V7 Q3,5 5,5 Z M7,3 V7 M17,3 V7 M3,10 H21 M7,14 H9 M12,14 H14"},
            {"bell","M4,17 C6,15 6,13 6,10 A6,6 0 0 1 18,10 C18,13 18,15 20,17 Z M10,20 Q12,22 14,20 M12,2 V4"},
            {"left","M14.5,5 L7.5,12 14.5,19"}, {"right","M9.5,5 L16.5,12 9.5,19"},
            {"plus","M12,5 V19 M5,12 H19"}, {"clock","M12,2.8 A9.2,9.2 0 1 1 11.99,2.8 Z M12,6.8 V12 L15.8,14"},
            {"note","M6,3.5 H17.5 Q20,3.5 20,6 V18.5 Q20,21 17.5,21 H6 Q3.5,21 3.5,18.5 V6 Q3.5,3.5 6,3.5 Z M7.5,8 H16 M7.5,12 H16 M7.5,16 H12"},
            {"check","M4.5,12.5 L9.5,17 19.5,6.5"}, {"close","M6,6 L18,18 M18,6 L6,18"},
            {"mail","M4.5,5 H19.5 Q21.5,5 21.5,7 V17 Q21.5,19 19.5,19 H4.5 Q2.5,19 2.5,17 V7 Q2.5,5 4.5,5 Z M3,6 L12,12.5 21,6"},
            {"inbox","M7,4.5 H17 L21,13 V19.5 H3 V13 Z M3,13 H8 L10,16 H14 L16,13 H21"},
            {"arrow","M5,12 H19 M13,6 L19,12 13,18"}, {"trash","M3.5,6 H20.5 M9,6 V3 H15 V6 M6,6 L7,20 H17 L18,6 M10,10 V16 M14,10 V16"},
            {"edit","M4,20 L8.5,19 20,7.5 16.5,4 5,15.5 Z M14,6.5 L17.5,10"},
            {"list","M3.5,6.5 L5,8 7.5,4.5 M11,6.5 H20.5 M3.5,13 L5,14.5 7.5,11 M11,13 H20.5 M4.5,19.5 H6.5 M11,19.5 H20.5"},
            {"chevron","M5,9 L12,16 19,9"}, {"book","M6,3 H17.5 Q20,3 20,5.5 V20.5 H6 Q3.5,20.5 3.5,18 V5.5 Q3.5,3 6,3 Z M7,3 V20 M10,8 H16 M10,12 H14.5"},
            {"sort","M3.5,5.5 H14 M3.5,11 H11 M3.5,16.5 H8 M17,5 V19 M13.5,15.5 L17,19 20.5,15.5"},
            {"min","M5,12 H19"}, {"max","M5.5,5.5 H18.5 V18.5 H5.5 Z"},
            {"restore","M9,5 H19 V15 M5,9 H15 V19 H5 Z"}
        };
        private static ControlTemplate buttonTemplate;
        private static SoundPlayer ding;
        private static readonly FontFamily typeface = new FontFamily("Segoe UI, Microsoft YaHei UI");

        public static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush found;
            if (colors.TryGetValue(hex, out found)) return found;
            found = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            found.Freeze();
            colors.Add(hex, found);
            return found;
        }

        public static TextBlock Txt(string text, double size, string color, bool bold = false)
        {
            return new TextBlock { Text = text, FontFamily = typeface, FontSize = size,
                Foreground = Brush(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center };
        }

        public static FrameworkElement Icon(string name, double size, string color)
        {
            string data;
            if (!paths.TryGetValue(name, out data)) data = paths["note"];
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(new Path { Data = Geometry.Parse(data), Stroke = Brush(color),
                StrokeThickness = 1.65, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round });
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }

        public static Button Button(object content, Action action, string bg = null, string fg = null)
        {
            if (buttonTemplate == null) {
                buttonTemplate = (ControlTemplate)XamlReader.Parse(
                    "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                    "<Grid><Border Background='{TemplateBinding Background}' CornerRadius='6' BorderThickness='{TemplateBinding BorderThickness}' BorderBrush='{TemplateBinding BorderBrush}'/>" +
                    "<Border x:Name='shade' CornerRadius='6'/><ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='True'/>" +
                    "<Border x:Name='focus' CornerRadius='6' BorderThickness='1' IsHitTestVisible='False'/></Grid>" +
                    "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='shade' Property='Background' Value='#0A000000'/></Trigger>" +
                    "<Trigger Property='IsPressed' Value='True'><Setter TargetName='shade' Property='Background' Value='#16000000'/></Trigger>" +
                    "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='focus' Property='BorderBrush' Value='#9DB4FC'/></Trigger>" +
                    "<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
            }
            var button = new Button {
                Content = content, Template = buttonTemplate, Background = Brush(bg ?? "#00000000"),
                Foreground = Brush(fg ?? "#3D3D3D"), BorderThickness = new Thickness(0), FontFamily = typeface,
                FontSize = 13, Padding = new Thickness(8,5,8,5), Cursor = Cursors.Hand, FocusVisualStyle = null,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
            };
            if (action != null) button.Click += delegate { action(); };
            return button;
        }

        public static void Ding()
        {
            if (ding == null) {
                const int rate = 44100, samples = rate * 3 / 10;
                var wave = new System.IO.MemoryStream();
                var writer = new System.IO.BinaryWriter(wave);
                writer.Write("RIFF".ToCharArray()); writer.Write(36 + samples * 2); writer.Write("WAVEfmt ".ToCharArray());
                writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2);
                writer.Write((short)2); writer.Write((short)16); writer.Write("data".ToCharArray()); writer.Write(samples * 2);
                for (int i = 0; i < samples; i++) {
                    double t = (double)i / rate, start = t < 0.09 ? 0 : 0.09;
                    double tone = Math.Sin(2 * Math.PI * (t < 0.09 ? 1318.5 : 1760) * t) * Math.Exp((start - t) * 14) * Math.Min(1, (t - start) * 400);
                    writer.Write((short)(tone * 9000));
                }
                wave.Position = 0;
                ding = new SoundPlayer(wave);
                ding.Load();
            }
            ding.Play();
        }

        public static ResourceDictionary Resources()
        {
            return (ResourceDictionary)XamlReader.Parse(
                "<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<Style TargetType='ScrollBar'><Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border x:Name='bar' Background='#D9D9D9' CornerRadius='3' Margin='1,0'/>" +
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bar' Property='Background' Value='#B3B3B3'/></Trigger></ControlTemplate.Triggers>" +
                "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid></ControlTemplate></Setter.Value></Setter></Style></ResourceDictionary>");
        }

        public static Border Line(bool vertical = false)
        {
            var border = new Border { Background = Brush("#EFEFEF") };
            if (vertical) border.Width = 1; else border.Height = 1;
            return border;
        }

        public static DrawingImage Logo()
        {
            var artwork = new DrawingGroup();
            using (var dc = artwork.Open()) {
                dc.DrawRoundedRectangle(Brush("#4772FA"), null, new Rect(0,0,40,40), 10,10);
                var pen = new Pen(Brush("#FFFFFF"), 2.1) { StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                dc.DrawGeometry(null, pen, Geometry.Parse("M11,10.5 H25.5 Q28,10.5 28,13 V17 M11,10.5 V29.5 H19.5 M15.5,15.5 H22.5 M15.5,20.5 H19.5"));
                dc.DrawGeometry(null, new Pen(Brush("#FFFFFF"), 2.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round },
                    Geometry.Parse("M21,25.5 L24.5,29 31,21.5"));
            }
            var image = new DrawingImage(artwork);
            image.Freeze();
            return image;
        }
    }
}
