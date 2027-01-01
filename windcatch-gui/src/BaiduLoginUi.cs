using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WindCatch
{
    public partial class MainWindow
    {
        private sealed class BaiduLoginAttempt
        {
            public volatile bool Cancelled;
        }

        private sealed class BaiduLoginState
        {
            public Window Dialog;
            public Image QrImage;
            public TextBlock Status;
            public TextBlock Hint;
            public Button RefreshButton;
            public Dispatcher Dispatcher;
            public volatile bool Closed;
            public string Cookie;
            public BaiduLoginAttempt CurrentAttempt;
        }

        private string ShowBaiduLoginDialog(Window owner)
        {
            var dialog = new Window();
            dialog.Title = "百度网盘登录";
            dialog.Width = 420;
            dialog.Height = 500;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dialog.Owner = owner;
            dialog.ShowInTaskbar = false;
            dialog.Background = WindowBg;
            dialog.Foreground = TextBrush;
            dialog.FontFamily = new FontFamily("Segoe UI");
            dialog.UseLayoutRounding = true;
            dialog.SnapsToDevicePixels = true;
            dialog.Icon = Icon;
            PrepareCustomDialog(dialog);

            var state = new BaiduLoginState();
            state.Dialog = dialog;
            state.Dispatcher = Dispatcher;

            var panel = new StackPanel();
            panel.Margin = new Thickness(26, 16, 26, 20);
            panel.Children.Add(new TextBlock
            {
                Text = "百度网盘登录",
                FontSize = 19,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            panel.Children.Add(new TextBlock
            {
                Text = "用手机上的百度网盘 App 扫一扫（需与转换卡绑定账号一致）",
                FontSize = 11.5,
                Foreground = MutedBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            });
            var qrFrame = new Border
            {
                Background = Brushes.White,
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 14, 0, 0)
            };
            state.QrImage = new Image { Width = 210, Height = 210, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(state.QrImage, BitmapScalingMode.NearestNeighbor);
            qrFrame.Child = state.QrImage;
            panel.Children.Add(qrFrame);
            state.Status = new TextBlock
            {
                Text = "正在获取二维码…",
                FontSize = 12,
                Foreground = MutedBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };
            panel.Children.Add(state.Status);
            state.Hint = new TextBlock
            {
                Text = "登录成功后 Cookie 会自动填回设置窗口，点「保存」生效。",
                FontSize = 11,
                Foreground = MutedBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            };
            panel.Children.Add(state.Hint);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            state.RefreshButton = MakeButton("刷新二维码", NeutralButtonBase, NeutralButtonHover, NeutralButtonPress);
            state.RefreshButton.IsEnabled = false;
            state.RefreshButton.Margin = new Thickness(0, 0, 8, 0);
            AutomationProperties.SetAutomationId(state.RefreshButton, "BaiduLoginRefreshButton");
            Button cancelButton = MakeButton("取消", NeutralButtonBase, NeutralButtonHover, NeutralButtonPress);
            AutomationProperties.SetAutomationId(cancelButton, "BaiduLoginCancelButton");
            buttons.Children.Add(state.RefreshButton);
            buttons.Children.Add(cancelButton);
            panel.Children.Add(buttons);
            cancelButton.Click += delegate { dialog.Close(); };
            state.RefreshButton.Click += delegate { StartBaiduLoginAttempt(state); };

            var windowRoot = new Grid();
            windowRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            windowRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            FrameworkElement titleStrip = BuildDialogTitleStrip(dialog, "BaiduLoginCloseButton");
            Grid.SetRow(titleStrip, 0);
            windowRoot.Children.Add(titleStrip);
            Grid.SetRow(panel, 1);
            windowRoot.Children.Add(panel);
            dialog.Content = WrapDialogContent(windowRoot);

            dialog.Closing += delegate
            {
                state.Closed = true;
                BaiduLoginAttempt attempt = state.CurrentAttempt;
                if (attempt != null) attempt.Cancelled = true;
                state.CurrentAttempt = null;
            };
            dialog.Loaded += delegate { StartBaiduLoginAttempt(state); };
            dialog.ShowDialog();
            BaiduLoginAttempt left = state.CurrentAttempt;
            if (left != null) left.Cancelled = true;
            return state.Cookie;
        }

        private void StartBaiduLoginAttempt(BaiduLoginState state)
        {
            BaiduLoginAttempt old = state.CurrentAttempt;
            if (old != null) old.Cancelled = true;
            var attempt = new BaiduLoginAttempt();
            state.CurrentAttempt = attempt;
            state.QrImage.Source = null;
            state.Status.Text = "正在获取二维码…";
            state.Status.Foreground = MutedBrush;
            state.Hint.Text = "登录成功后 Cookie 会自动填回设置窗口，点「保存」生效。";
            state.Hint.Foreground = MutedBrush;
            state.RefreshButton.IsEnabled = false;
            Task.Factory.StartNew(delegate { RunBaiduLoginAttempt(state, attempt); });
        }

        private static bool IsBaiduLoginAttemptCurrent(BaiduLoginState state, BaiduLoginAttempt attempt)
        {
            return state != null && attempt != null && !state.Closed && !attempt.Cancelled && state.CurrentAttempt == attempt;
        }

        private void RunBaiduLoginAttempt(BaiduLoginState state, BaiduLoginAttempt attempt)
        {
            try
            {
                BaiduQrCodeInfo qr = Engine.RequestBaiduQrLogin();
                if (!IsBaiduLoginAttemptCurrent(state, attempt)) return;
                if (!string.IsNullOrEmpty(qr.Error))
                {
                    FailBaiduLoginAttempt(state, attempt, "获取登录二维码失败：" + qr.Error);
                    return;
                }
                byte[] imageBytes = Engine.DownloadBaiduQrImage(qr.ImageUrl);
                if (!IsBaiduLoginAttemptCurrent(state, attempt)) return;
                if (imageBytes == null || imageBytes.Length == 0)
                {
                    FailBaiduLoginAttempt(state, attempt, "百度登录二维码为空，请重试。");
                    return;
                }
                BitmapImage bitmap = LoadBaiduQrBitmap(imageBytes);
                DispatchBaiduLogin(state, attempt, delegate
                {
                    state.QrImage.Source = bitmap;
                    state.Status.Text = "请用手机上的百度网盘 App 扫码";
                    state.Status.Foreground = MutedBrush;
                    state.RefreshButton.IsEnabled = true;
                });

                DateTime deadline = DateTime.UtcNow.AddMinutes(4);
                bool scannedShown = false;
                while (IsBaiduLoginAttemptCurrent(state, attempt) && DateTime.UtcNow < deadline)
                {
                    BaiduQrPollInfo poll = Engine.PollBaiduQrLogin(qr.Sign);
                    if (!IsBaiduLoginAttemptCurrent(state, attempt)) return;
                    if (poll != null)
                    {
                        if (!string.IsNullOrEmpty(poll.Token))
                        {
                            BaiduLoginResult login = Engine.CompleteBaiduQrLogin(poll.Token);
                            if (!IsBaiduLoginAttemptCurrent(state, attempt)) return;
                            if (!string.IsNullOrEmpty(login.Error) || string.IsNullOrEmpty(login.Bduss) || string.IsNullOrEmpty(login.Stoken))
                            {
                                string message = !string.IsNullOrEmpty(login.Error) ? login.Error : "百度登录未完成，请重试。";
                                FailBaiduLoginAttempt(state, attempt, message);
                                return;
                            }
                            string cookie = "BDUSS=" + login.Bduss + "; STOKEN=" + login.Stoken;
                            DispatchBaiduLogin(state, attempt, delegate
                            {
                                state.Cookie = cookie;
                                state.Closed = true;
                                attempt.Cancelled = true;
                                state.CurrentAttempt = null;
                                state.Dialog.Close();
                            });
                            return;
                        }
                        if (poll.Scanned && !scannedShown)
                        {
                            scannedShown = true;
                            DispatchBaiduLogin(state, attempt, delegate
                            {
                                state.Status.Text = "已扫码，请在手机上确认登录";
                                state.Status.Foreground = SuccessBrush;
                            });
                        }
                    }
                    if (!IsBaiduLoginAttemptCurrent(state, attempt)) return;
                    Thread.Sleep(1500);
                }
                if (IsBaiduLoginAttemptCurrent(state, attempt))
                {
                    DispatchBaiduLogin(state, attempt, delegate
                    {
                        state.Status.Text = "二维码已过期，请点「刷新二维码」";
                        state.Status.Foreground = ErrorBrush;
                        state.RefreshButton.IsEnabled = true;
                    });
                }
            }
            catch (Exception ex)
            {
                FailBaiduLoginAttempt(state, attempt, ex.Message);
            }
        }

        private void FailBaiduLoginAttempt(BaiduLoginState state, BaiduLoginAttempt attempt, string message)
        {
            if (!IsBaiduLoginAttemptCurrent(state, attempt)) return;
            DispatchBaiduLogin(state, attempt, delegate
            {
                state.Status.Text = message;
                state.Status.Foreground = ErrorBrush;
                state.RefreshButton.IsEnabled = true;
            });
        }

        private static void DispatchBaiduLogin(BaiduLoginState state, BaiduLoginAttempt attempt, Action action)
        {
            try
            {
                state.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (IsBaiduLoginAttemptCurrent(state, attempt)) action();
                }));
            }
            catch { }
        }

        private static BitmapImage LoadBaiduQrBitmap(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
    }
}
