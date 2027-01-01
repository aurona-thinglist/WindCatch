using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace WindCatch
{
    // Thin progress track: determinate fill in code, sliding bar when percent is unknown.
    public class ProgressStrip : Grid
    {
        private readonly Border fill;
        private readonly DispatcherTimer timer;
        private double percent;
        private bool indeterminate;
        private double phase;

        public ProgressStrip() : this(false)
        {
        }

        public ProgressStrip(bool darkMode)
        {
            Height = 6;
            var track = new Border
            {
                Background = darkMode
                    ? new SolidColorBrush(Color.FromRgb(0x30, 0x37, 0x45))
                    : new SolidColorBrush(Color.FromRgb(0xE6, 0xE9, 0xEE)),
                CornerRadius = new CornerRadius(3)
            };
            fill = new Border
            {
                Background = darkMode
                    ? new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C))
                    : new SolidColorBrush(Color.FromRgb(0x2D, 0xBE, 0x6C)),
                CornerRadius = new CornerRadius(3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 0
            };
            Children.Add(track);
            Children.Add(fill);
            SizeChanged += delegate { Layout(); };
            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(40);
            timer.Tick += delegate { Tick(); };
        }

        public void Reset()
        {
            indeterminate = false;
            percent = 0;
            timer.Stop();
            Layout();
        }

        public void SetDeterminate(double value)
        {
            indeterminate = false;
            timer.Stop();
            if (value < 0) value = 0;
            if (value > 100) value = 100;
            percent = value;
            Layout();
        }

        public void SetIndeterminate()
        {
            if (indeterminate) return;
            indeterminate = true;
            phase = 0;
            timer.Start();
            Layout();
        }

        private void Tick()
        {
            if (!indeterminate)
            {
                timer.Stop();
                return;
            }
            phase += 0.045;
            if (phase >= 2) phase -= 2;
            Layout();
        }

        private void Layout()
        {
            double width = ActualWidth;
            if (width <= 0) return;
            if (indeterminate)
            {
                double barWidth = Math.Max(36, width * 0.28);
                double t = phase <= 1 ? phase : 2 - phase;
                fill.Width = barWidth;
                fill.Margin = new Thickness((width - barWidth) * t, 0, 0, 0);
            }
            else
            {
                fill.Margin = new Thickness(0);
                fill.Width = width * percent / 100.0;
            }
        }
    }
}
