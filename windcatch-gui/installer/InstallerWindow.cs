using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WindCatchSetup
{
    public sealed class InstallerWindow : Window
    {
        private readonly SetupOptions _options;
        private readonly string _initialInstallDir;
        private readonly string _installedVersion;
        private bool _installed;
        private SetupResult _result;
        private TextBox _installDirBox;
        private Button _browseButton;
        private Button _cancelButton;
        private Button _installButton;
        private Button _finishButton;
        private CheckBox _launchCheck;
        private TextBox _changelogBox;
        private TextBlock _statusText;
        private TextBlock _installedPathText;
        private ProgressBar _progressBar;
        private Grid _installPage;
        private Grid _finishPage;

        private static readonly Brush WindowBg = new SolidColorBrush(Color.FromRgb(0xF4, 0xF5, 0xF7));
        private static readonly Brush CardBg = Brushes.White;
        private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37));
        private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
        private static readonly Brush LineBrush = new SolidColorBrush(Color.FromRgb(0xDD, 0xE3, 0xEA));
        private static readonly Brush FieldBg = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC));

        public InstallerWindow(SetupOptions options)
        {
            _options = options;
            _initialInstallDir = SetupCore.GetInitialInstallDir(options.InstallDir);
            _installedVersion = SetupCore.GetInstalledVersion();

            Title = "捕风 WindCatch 安装程序";
            Width = 640;
            Height = 600;
            MinWidth = 640;
            MinHeight = 600;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            Background = WindowBg;
            Foreground = TextBrush;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Content = BuildContent();
        }

        public static ImageSource LoadAppIcon()
        {
            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                using (Stream stream = assembly.GetManifestResourceStream("app.ico"))
                {
                    if (stream == null)
                    {
                        return null;
                    }
                    IconBitmapDecoder decoder = new IconBitmapDecoder(stream,
                        BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    BitmapFrame best = null;
                    foreach (BitmapFrame frame in decoder.Frames)
                    {
                        if (best == null || frame.PixelWidth > best.PixelWidth)
                        {
                            best = frame;
                        }
                    }
                    return best;
                }
            }
            catch
            {
                return null;
            }
        }

        private UIElement BuildContent()
        {
            Grid root = new Grid();
            root.Margin = new Thickness(26, 24, 26, 22);
            _installPage = BuildInstallPage();
            _finishPage = BuildFinishPage();
            _finishPage.Visibility = Visibility.Collapsed;
            root.Children.Add(_installPage);
            root.Children.Add(_finishPage);
            return root;
        }

        private Grid BuildInstallPage()
        {
            Grid page = new Grid();
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            FrameworkElement header = BuildHeader("安装 捕风 WindCatch");
            Grid.SetRow(header, 0);
            page.Children.Add(header);

            StackPanel content = new StackPanel();
            content.Margin = new Thickness(0, 18, 0, 0);
            Grid.SetRow(content, 1);
            page.Children.Add(content);

            Border locationCard = new Border();
            locationCard.Background = CardBg;
            locationCard.BorderBrush = LineBrush;
            locationCard.BorderThickness = new Thickness(1);
            locationCard.CornerRadius = new CornerRadius(14);
            locationCard.Padding = new Thickness(16, 14, 16, 14);
            content.Children.Add(locationCard);

            StackPanel locationPanel = new StackPanel();
            locationPanel.Children.Add(new TextBlock
            {
                Text = "安装目录",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });

            Grid pathRow = new Grid();
            pathRow.Margin = new Thickness(0, 8, 0, 0);
            pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border pathFrame = new Border();
            pathFrame.Background = FieldBg;
            pathFrame.BorderBrush = LineBrush;
            pathFrame.BorderThickness = new Thickness(1);
            pathFrame.CornerRadius = new CornerRadius(8);
            pathFrame.Padding = new Thickness(10, 5, 10, 5);
            pathFrame.MinHeight = 36;

            _installDirBox = new TextBox();
            _installDirBox.Text = _initialInstallDir;
            _installDirBox.FontFamily = new FontFamily("Consolas");
            _installDirBox.FontSize = 12;
            _installDirBox.Foreground = TextBrush;
            _installDirBox.Background = Brushes.Transparent;
            _installDirBox.BorderThickness = new Thickness(0);
            _installDirBox.Padding = new Thickness(0);
            _installDirBox.VerticalContentAlignment = VerticalAlignment.Center;
            _installDirBox.LostFocus += OnInstallDirLostFocus;
            AutomationProperties.SetAutomationId(_installDirBox, "InstallDirBox");
            pathFrame.Child = _installDirBox;
            Grid.SetColumn(pathFrame, 0);
            pathRow.Children.Add(pathFrame);

            _browseButton = MakeButton("浏览…", false);
            _browseButton.MinWidth = 72;
            _browseButton.Height = 34;
            _browseButton.FontSize = 12;
            _browseButton.Margin = new Thickness(8, 0, 0, 0);
            _browseButton.Click += OnBrowseClick;
            AutomationProperties.SetAutomationId(_browseButton, "BrowseButton");
            Grid.SetColumn(_browseButton, 1);
            pathRow.Children.Add(_browseButton);
            locationPanel.Children.Add(pathRow);

            locationPanel.Children.Add(new TextBlock
            {
                Text = "默认装到 C:\\Program Files\\WindCatch（需要管理员权限）；选择父目录会自动补上 WindCatch；会创建桌面和开始菜单快捷方式。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 7, 0, 0)
            });
            locationCard.Child = locationPanel;

            StackPanel logHeader = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            logHeader.Children.Add(new TextBlock { Text = "更新日志", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = TextBrush });
            logHeader.Children.Add(new TextBlock { Text = SetupCore.Version, FontSize = 11, Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 0, 1) });
            content.Children.Add(logHeader);

            Border logFrame = new Border();
            logFrame.Background = CardBg;
            logFrame.BorderBrush = LineBrush;
            logFrame.BorderThickness = new Thickness(1);
            logFrame.CornerRadius = new CornerRadius(10);
            logFrame.Padding = new Thickness(10, 8, 10, 8);
            logFrame.Margin = new Thickness(0, 7, 0, 0);

            _changelogBox = new TextBox();
            _changelogBox.Text = LoadChangelog();
            _changelogBox.IsReadOnly = true;
            _changelogBox.AcceptsReturn = true;
            _changelogBox.TextWrapping = TextWrapping.Wrap;
            _changelogBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _changelogBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _changelogBox.Background = Brushes.Transparent;
            _changelogBox.Foreground = MutedBrush;
            _changelogBox.BorderThickness = new Thickness(0);
            _changelogBox.Padding = new Thickness(0);
            _changelogBox.FontFamily = new FontFamily("Microsoft YaHei UI");
            _changelogBox.FontSize = 11.5;
            _changelogBox.Height = 160;
            AutomationProperties.SetAutomationId(_changelogBox, "ChangelogBox");
            logFrame.Child = _changelogBox;
            content.Children.Add(logFrame);

            Grid bottom = new Grid();
            bottom.Margin = new Thickness(0, 12, 0, 0);
            bottom.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            bottom.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _progressBar = new ProgressBar();
            _progressBar.IsIndeterminate = true;
            _progressBar.Height = 4;
            _progressBar.Foreground = new SolidColorBrush(Color.FromRgb(0x2D, 0xBE, 0x6C));
            _progressBar.Background = new SolidColorBrush(Color.FromRgb(0xE5, 0xEB, 0xF1));
            _progressBar.BorderThickness = new Thickness(0);
            _progressBar.Visibility = Visibility.Collapsed;
            _progressBar.Margin = new Thickness(0, 0, 0, 12);
            Grid.SetRow(_progressBar, 0);
            bottom.Children.Add(_progressBar);

            Grid buttonRow = new Grid();
            buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _statusText = new TextBlock();
            _statusText.Text = "点击「安装」开始。";
            _statusText.FontSize = 12;
            _statusText.Foreground = MutedBrush;
            _statusText.VerticalAlignment = VerticalAlignment.Center;
            _statusText.TextWrapping = TextWrapping.Wrap;
            _statusText.Margin = new Thickness(0, 0, 16, 0);
            AutomationProperties.SetAutomationId(_statusText, "InstallStatus");
            Grid.SetColumn(_statusText, 0);
            buttonRow.Children.Add(_statusText);

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal };
            _cancelButton = MakeButton("取消", false);
            _cancelButton.Margin = new Thickness(0, 0, 8, 0);
            _cancelButton.Click += OnCancelClick;
            AutomationProperties.SetAutomationId(_cancelButton, "CancelButton");
            buttons.Children.Add(_cancelButton);

            _installButton = MakeButton("安装", true);
            _installButton.Click += OnInstallClick;
            AutomationProperties.SetAutomationId(_installButton, "InstallButton");
            buttons.Children.Add(_installButton);
            Grid.SetColumn(buttons, 1);
            buttonRow.Children.Add(buttons);

            Grid.SetRow(buttonRow, 1);
            bottom.Children.Add(buttonRow);
            Grid.SetRow(bottom, 2);
            page.Children.Add(bottom);
            return page;
        }

        private Grid BuildFinishPage()
        {
            Grid page = new Grid();
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            FrameworkElement header = BuildHeader("安装完成");
            Grid.SetRow(header, 0);
            page.Children.Add(header);

            Border card = new Border();
            card.Background = CardBg;
            card.BorderBrush = LineBrush;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(14);
            card.Padding = new Thickness(20, 20, 20, 20);
            card.Margin = new Thickness(0, 22, 0, 0);
            card.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetRow(card, 1);
            page.Children.Add(card);

            StackPanel cardPanel = new StackPanel();
            cardPanel.Children.Add(new TextBlock
            {
                Text = "捕风 WindCatch 已正确安装。",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            cardPanel.Children.Add(new TextBlock
            {
                Text = "安装位置",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 14, 0, 4)
            });
            _installedPathText = new TextBlock();
            _installedPathText.FontFamily = new FontFamily("Consolas");
            _installedPathText.FontSize = 12;
            _installedPathText.Foreground = TextBrush;
            _installedPathText.TextWrapping = TextWrapping.Wrap;
            cardPanel.Children.Add(_installedPathText);

            _launchCheck = new CheckBox();
            _launchCheck.Content = "运行 捕风 WindCatch";
            _launchCheck.FontSize = 13.5;
            _launchCheck.Foreground = TextBrush;
            _launchCheck.Cursor = Cursors.Hand;
            _launchCheck.Margin = new Thickness(0, 24, 0, 0);
            AutomationProperties.SetAutomationId(_launchCheck, "LaunchAfterInstallCheck");
            AutomationProperties.SetName(_launchCheck, "运行 捕风 WindCatch");
            cardPanel.Children.Add(_launchCheck);

            cardPanel.Children.Add(new TextBlock
            {
                Text = "可以随时从桌面或开始菜单启动；也在 Windows 设置 → 应用 中卸载。",
                FontSize = 11.5,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 16, 0, 0)
            });
            card.Child = cardPanel;

            _finishButton = MakeButton("完成", true);
            _finishButton.HorizontalAlignment = HorizontalAlignment.Right;
            _finishButton.Click += OnFinishClick;
            AutomationProperties.SetAutomationId(_finishButton, "FinishButton");
            Grid.SetRow(_finishButton, 2);
            page.Children.Add(_finishButton);
            return page;
        }

        private FrameworkElement BuildHeader(string titleText)
        {
            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Image iconImage = new Image();
            iconImage.Source = LoadAppIcon();
            iconImage.Width = 56;
            iconImage.Height = 56;
            iconImage.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(iconImage, 0);
            header.Children.Add(iconImage);

            StackPanel text = new StackPanel();
            text.Margin = new Thickness(14, 0, 0, 0);
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Children.Add(new TextBlock
            {
                Text = titleText,
                FontSize = 24,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            text.Children.Add(new TextBlock
            {
                Text = "版本 " + SetupCore.Version + " · Windows 视频下载器",
                FontSize = 13,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 4, 0, 0)
            });
            if (titleText == "安装 捕风 WindCatch" && !string.IsNullOrEmpty(_installedVersion))
            {
                string note = string.Equals(_installedVersion, SetupCore.Version, StringComparison.OrdinalIgnoreCase)
                    ? "已安装 " + _installedVersion + "，可在此覆盖重装。"
                    : "检测到已安装版本 " + _installedVersion + "，将更新到 " + SetupCore.Version + "。";
                text.Children.Add(new TextBlock
                {
                    Text = note,
                    FontSize = 12,
                    Foreground = MutedBrush,
                    Margin = new Thickness(0, 5, 0, 0)
                });
            }
            Grid.SetColumn(text, 1);
            header.Children.Add(text);
            return header;
        }

        private static string LoadChangelog()
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("changelog.txt"))
                {
                    if (stream == null)
                    {
                        return "";
                    }
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        return reader.ReadToEnd();
                    }
                }
            }
            catch
            {
                return "";
            }
        }

        private static Button MakeButton(string text, bool primary)
        {
            Button button = new Button();
            button.Content = text;
            button.FontSize = 13;
            button.FontWeight = FontWeights.SemiBold;
            button.Cursor = Cursors.Hand;
            button.BorderThickness = new Thickness(0);
            button.MinWidth = 96;
            button.Height = 36;
            string baseColor = primary ? "#2DBE6C" : "#E9EDF2";
            string hoverColor = primary ? "#4FCE86" : "#DCE3EA";
            string pressColor = primary ? "#21A25A" : "#D0D9E2";
            button.Foreground = primary ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x4B, 0x55, 0x63));
            string template =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "<Border x:Name='bd' Background='" + baseColor + "' CornerRadius='9'>" +
                "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='16,0,16,0'/>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='" + hoverColor + "'/></Trigger>" +
                "<Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Background' Value='" + pressColor + "'/></Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.35'/></Trigger>" +
                "</ControlTemplate.Triggers></ControlTemplate>";
            button.Template = (ControlTemplate)XamlReader.Parse(template);
            return button;
        }

        private void SetBusy(bool busy)
        {
            _installButton.IsEnabled = !busy;
            _cancelButton.IsEnabled = !busy;
            _installDirBox.IsEnabled = !busy;
            _browseButton.IsEnabled = !busy;
            _progressBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnInstallClick(object sender, RoutedEventArgs e)
        {
            if (_installed || !_installButton.IsEnabled)
            {
                return;
            }
            string selectedDir = (_installDirBox.Text ?? "").Trim();
            if (selectedDir.Length == 0)
            {
                MessageBox.Show(this, "请填写安装目录。", "捕风 WindCatch 安装程序", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            selectedDir = SetupCore.EnsureInstallFolder(selectedDir);
            _installDirBox.Text = selectedDir;
            string fullDir;
            try
            {
                fullDir = Path.GetFullPath(selectedDir);
            }
            catch
            {
                MessageBox.Show(this, "安装目录不是有效路径。", "捕风 WindCatch 安装程序", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            List<Process> running = SetupCore.GetRunningInstances(fullDir);
            if (running.Count > 0)
            {
                MessageBoxResult answer = MessageBox.Show(
                    this,
                    "检测到 捕风 WindCatch 正在运行。安装前需要关闭它，是否继续？",
                    "捕风 WindCatch 安装程序", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes)
                {
                    return;
                }
                SetupCore.CloseRunningInstances(running);
                System.Threading.Thread.Sleep(350);
            }

            SetBusy(true);
            _statusText.Text = "正在安装…";
            Dispatcher.BeginInvoke(new Action(DoInstall), DispatcherPriority.Background);
        }

        private void DoInstall()
        {
            SetupOptions options = new SetupOptions();
            options.InstallDir = (_installDirBox.Text ?? "").Trim();
            options.CreateDesktopShortcut = _options.CreateDesktopShortcut;
            options.CreateStartMenuShortcut = _options.CreateStartMenuShortcut;
            options.WriteRegistry = _options.WriteRegistry;
            options.LaunchAfterInstall = false;

            SetupResult result = SetupCore.Install(options);
            if (!result.Success)
            {
                _statusText.Text = "安装失败。";
                SetBusy(false);
                MessageBox.Show(this, result.Error, "安装失败", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            _installed = true;
            _result = result;
            _progressBar.Visibility = Visibility.Collapsed;
            _installedPathText.Text = result.InstallDir;
            _launchCheck.IsChecked = true;
            _installPage.Visibility = Visibility.Collapsed;
            _finishPage.Visibility = Visibility.Visible;
            Title = "捕风 WindCatch 安装程序 - 安装完成";
            _finishButton.Focus();

            if (result.Warnings.Count > 0)
            {
                MessageBox.Show(this, string.Join("\n", result.Warnings.ToArray()),
                    "安装完成，但有提醒", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnFinishClick(object sender, RoutedEventArgs e)
        {
            if (_installed && _result != null && _launchCheck.IsChecked == true)
            {
                try
                {
                    SetupCore.LaunchApp(_result.ExePath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "启动 捕风 WindCatch 失败：" + ex.Message,
                        "捕风 WindCatch 安装程序", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }
            Close();
        }

        private void OnBrowseClick(object sender, RoutedEventArgs e)
        {
            if (_installed)
            {
                return;
            }
            string current = (_installDirBox.Text ?? "").Trim();
            using (System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "选择 捕风 WindCatch 的安装目录";
                dialog.ShowNewFolderButton = true;
                dialog.RootFolder = Environment.SpecialFolder.MyComputer;
                try
                {
                    string existing = current;
                    while (!string.IsNullOrEmpty(existing) && !Directory.Exists(existing))
                    {
                        string parent = Path.GetDirectoryName(existing);
                        if (parent == existing)
                        {
                            existing = null;
                            break;
                        }
                        existing = parent;
                    }
                    if (!string.IsNullOrEmpty(existing))
                    {
                        dialog.SelectedPath = existing;
                    }
                }
                catch
                {
                }
                WindowHandleWrapper owner = new WindowHandleWrapper(new WindowInteropHelper(this).Handle);
                if (dialog.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK)
                {
                    string selected = SetupCore.EnsureInstallFolder(dialog.SelectedPath);
                    _installDirBox.Text = selected;
                    _installDirBox.CaretIndex = selected.Length;
                }
            }
        }

        private void OnInstallDirLostFocus(object sender, RoutedEventArgs e)
        {
            if (_installed)
            {
                return;
            }
            string current = (_installDirBox.Text ?? "").Trim();
            if (current.Length == 0)
            {
                return;
            }
            string completed = SetupCore.EnsureInstallFolder(current);
            if (!string.Equals(completed, current, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(completed))
            {
                _installDirBox.Text = completed;
                _installDirBox.CaretIndex = completed.Length;
            }
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private sealed class WindowHandleWrapper : System.Windows.Forms.IWin32Window
        {
            private readonly IntPtr _handle;

            public WindowHandleWrapper(IntPtr handle)
            {
                _handle = handle;
            }

            public IntPtr Handle
            {
                get { return _handle; }
            }
        }
    }
}
