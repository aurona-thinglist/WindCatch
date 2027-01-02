using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace WindCatch
{
    public partial class MainWindow : Window
    {
        private readonly SolidColorBrush WindowBg;
        private readonly SolidColorBrush FieldBg;
        private readonly SolidColorBrush CardBg;
        private readonly SolidColorBrush LineBrush;
        private readonly SolidColorBrush TextBrush;
        private readonly SolidColorBrush MutedBrush;
        private readonly SolidColorBrush AccentBrush;
        private readonly SolidColorBrush SuccessBrush;
        private readonly SolidColorBrush ErrorBrush;
        private bool darkMode;

        private const string AppVersion = "1.7.5";
        private static readonly Regex SpeedRegex = new Regex(@"(?i)(\d+(?:\.\d+)?)\s*(TiB|TB|GiB|GB|MiB|MB|KiB|KB|B|T|G|M|K)\s*/\s*s", RegexOptions.Compiled);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        private const string TrafficLightTemplate =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
            "<Border x:Name='circle' Width='14' Height='14' CornerRadius='7' Background='__COLOR__'>" +
            "<ContentPresenter x:Name='glyph' HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Hidden'/>" +
            "</Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='glyph' Property='Visibility' Value='Visible'/></Trigger>" +
            "<Trigger Property='IsPressed' Value='True'><Setter TargetName='circle' Property='Opacity' Value='0.7'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='circle' Property='Opacity' Value='0.3'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>";

        private const string GhostButtonTemplate =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
            "<Border x:Name='bd' Background='#00000000' CornerRadius='8'>" +
            "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
            "</Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='__HOVER__'/></Trigger>" +
            "<Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Background' Value='__PRESS__'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.35'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>";

        private const string MenuRowTemplate =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
            "<Border x:Name='bd' Background='Transparent' CornerRadius='6'>" +
            "<ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Left' VerticalAlignment='Center' RecognizesAccessKey='True'/>" +
            "</Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='__MENU_HOVER__'/></Trigger>" +
            "<Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Background' Value='__MENU_PRESS__'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>";

        private const string SettingsNavTemplate =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
            "<Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='8'>" +
            "<ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Left' VerticalAlignment='Center' RecognizesAccessKey='True'/>" +
            "</Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='__NAV_HOVER__'/></Trigger>" +
            "<Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Background' Value='__NAV_PRESS__'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>";

        private const string FlatButtonTemplate =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
            "<Border x:Name='bd' Background='#00000000' CornerRadius='8'>" +
            "<ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='True'/>" +
            "</Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='__HOVER__'/></Trigger>" +
            "<Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Background' Value='__PRESS__'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.35'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>";

        private const string ButtonTemplate =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
            "<Border x:Name='bd' Background='__BASE__' CornerRadius='10'>" +
            "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='18,9,18,9' RecognizesAccessKey='True'/>" +
            "</Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='__HOVER__'/></Trigger>" +
            "<Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Background' Value='__PRESS__'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='bd' Property='Opacity' Value='0.4'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>";

        private const string CheckBoxTemplate =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'>" +
            "<StackPanel Orientation='Horizontal' Background='Transparent'>" +
            "<Border x:Name='box' Width='17' Height='17' CornerRadius='5' Background='__CHECK_BG__' BorderBrush='__CHECK_BORDER__' BorderThickness='1'>" +
            "<Path x:Name='tick' Data='M3.5,8.5 L7,12 L13.5,5' Stroke='#FFFFFF' StrokeThickness='2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Visibility='Collapsed'/>" +
            "</Border>" +
            "<ContentPresenter Margin='8,0,0,0' VerticalAlignment='Center'/>" +
            "</StackPanel>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsChecked' Value='True'><Setter TargetName='tick' Property='Visibility' Value='Visible'/><Setter TargetName='box' Property='Background' Value='#2DBE6C'/><Setter TargetName='box' Property='BorderBrush' Value='#2DBE6C'/></Trigger>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='__CHECK_HOVER__'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>";

        private TextBox urlBox;
        private TextBlock urlHint;
        private TextBox folderBox;
        private string customDefaultFolder;
        private bool autoOpenAfterDownload;
        private string bilibiliCookie;
        private string baiduCard;
        private string baiduBduss;
        private string baiduStoken;
        private string baiduConverterBase;
        private bool baiduDeleteAfterDownload;
        private Button menuButton;
        private Popup appMenuPopup;
        private Button startButton;
        private Button cancelButton;
        private Button openButton;
        private TextBlock statusText;
        private ProgressStrip progress;
        private TextBox logBox;
        private Border logFrame;
        private TextBlock cardTitle;
        private TextBlock cardSubtitle;
        private Border idleCard;
        private StackPanel activePanel;
        private StackPanel historyPanel;
        private ScrollViewer cardsScroll;
        private DispatcherTimer speedTimer;
        private TextBlock downloadCountText;
        private readonly List<DownloadTask> activeTasks = new List<DownloadTask>();
        private int taskSequence;
        private string lastSavedPath;

        private enum TaskStage
        {
            Preparing,
            Resolving,
            Downloading,
            CleaningUp,
            Finished
        }

        private sealed class DownloadTask
        {
            public string Id;
            public int Number;
            public string SourceUrl;
            public string Folder;
            public string RawText;
            public string LogName;
            public string Title = "";
            public string Subtitle = "";
            public string Outcome = "";
            public string LastLog;
            public string SavedPath;
            public TaskStage Stage;
            public bool ResolveCancelled;
            public bool Cancelling;
            public List<string> BaiduTargetPaths;
            public string BaiduBduss;
            public string BaiduStoken;
            public bool BaiduCleanup;
            public DownloadPlan Plan;
            public DownloadRunner Runner;
            public Border Card;
            public TextBlock TitleText;
            public TextBlock SubtitleText;
            public TextBlock StatusText;
            public TextBlock SpeedText;
            public ProgressStrip Progress;
            public Button CancelButton;
            public double? ReportedSpeed;
            public DateTime ReportedSpeedAtUtc;
            public long SpeedSampleBytes;
            public bool SpeedHasSample;
            public DateTime SpeedSampleAtUtc;
            public bool IsActive { get { return Stage != TaskStage.Finished; } }
        }

        public MainWindow()
        {
            darkMode = LoadThemeSetting();
            WindowBg = Solid(darkMode ? "#1B1F27" : "#F4F5F7");
            FieldBg = Solid(darkMode ? "#232833" : "#FFFFFF");
            CardBg = Solid(darkMode ? "#212630" : "#FFFFFF");
            LineBrush = Solid(darkMode ? "#343B48" : "#E3E6EB");
            TextBrush = Solid(darkMode ? "#E8EAF0" : "#1F2329");
            MutedBrush = Solid(darkMode ? "#8C95A6" : "#7A8291");
            AccentBrush = Solid("#2DBE6C");
            SuccessBrush = Solid(darkMode ? "#3DD68C" : "#1FA55A");
            ErrorBrush = Solid(darkMode ? "#FF6B6B" : "#E5484D");
            Title = "WindCatch";
            Width = 880;
            Height = 500;
            MinWidth = 760;
            MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            var windowChrome = new WindowChrome();
            windowChrome.CaptionHeight = 0;
            windowChrome.ResizeBorderThickness = new Thickness(6);
            windowChrome.GlassFrameThickness = new Thickness(0);
            windowChrome.CornerRadius = new CornerRadius(0);
            windowChrome.UseAeroCaptionButtons = false;
            WindowChrome.SetWindowChrome(this, windowChrome);
            ApplyRoundedCorners(this);
            Background = WindowBg;
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            try
            {
                var decoder = new IconBitmapDecoder(new Uri("pack://application:,,,/app.ico", UriKind.Absolute), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Icon = decoder.Frames[0];
            }
            catch { }

            var root = new Grid();
            root.Margin = new Thickness(26, 12, 26, 14);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // top strip: macOS style traffic lights (red=close, yellow=minimize, green=download) + drag area
            var topStrip = new Grid();
            topStrip.Height = 28;
            topStrip.Background = Brushes.Transparent;
            topStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lights = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button closeButton = MakeTrafficLight("×", "#FF5F57", "#4D0000", "关闭", "CloseButton", delegate { Close(); });
            Button minimizeButton = MakeTrafficLight("−", "#FEBC2E", "#995700", "最小化", "MinimizeButton", delegate { WindowState = WindowState.Minimized; });
            Button maximizeButton = MakeTrafficLight("+", "#28C840", "#006500", "全屏 / 还原", "MaximizeButton", delegate { ToggleMaximize(); });
            closeButton.Margin = new Thickness(0, 0, 8, 0);
            minimizeButton.Margin = new Thickness(0, 0, 8, 0);
            lights.Children.Add(closeButton);
            lights.Children.Add(minimizeButton);
            lights.Children.Add(maximizeButton);
            topStrip.Children.Add(lights);
            menuButton = MakeGhostButton("⋯");
            menuButton.Width = 30;
            menuButton.Height = 24;
            ((TextBlock)menuButton.Content).FontSize = 18;
            menuButton.HorizontalAlignment = HorizontalAlignment.Right;
            menuButton.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(menuButton, "MoreMenuButton");
            AutomationProperties.SetName(menuButton, "更多");
            menuButton.Click += delegate { ShowAppMenu(); };
            Grid.SetColumn(menuButton, 1);
            topStrip.Children.Add(menuButton);
            topStrip.MouseLeftButtonDown += OnTitleBarMouseDown;
            topStrip.Margin = new Thickness(-14, -8, 0, 0);
            Grid.SetRow(topStrip, 0);
            root.Children.Add(topStrip);

            // header
            var header = new StackPanel();
            var brandRow = new StackPanel { Orientation = Orientation.Horizontal };
            brandRow.Children.Add(new TextBlock { Text = "捕风", FontSize = 28, FontWeight = FontWeights.SemiBold, Foreground = TextBrush });
            brandRow.Children.Add(new TextBlock { Text = "WindCatch", FontSize = 13, Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(9, 0, 0, 5) });
            header.Children.Add(brandRow);
            header.Children.Add(new TextBlock { Text = "追风撷影，捕风入匣", FontSize = 13, Foreground = MutedBrush, Margin = new Thickness(0, 4, 0, 0) });
            header.MouseLeftButtonDown += OnTitleBarMouseDown;
            Grid.SetRow(header, 1);
            root.Children.Add(header);

            // URL row
            var urlRow = new Grid();
            urlRow.Margin = new Thickness(0, 16, 0, 0);
            urlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            urlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Border urlFrame;
            urlFrame = MakeField(false, out urlBox);
            urlBox.FontSize = 15;
            urlBox.MinHeight = 44;
            urlFrame.CornerRadius = new CornerRadius(12);
            var urlGrid = new Grid();
            urlGrid.Children.Add(urlFrame);
            urlHint = new TextBlock
            {
                Text = "粘贴链接到这里",
                Foreground = MutedBrush,
                FontSize = 14,
                Margin = new Thickness(14, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            urlGrid.Children.Add(urlHint);
            urlRow.Children.Add(urlGrid);
            urlBox.TextChanged += delegate
            {
                urlHint.Visibility = string.IsNullOrEmpty(urlBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            urlBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    StartDownload();
                }
            };
            DataObject.AddPastingHandler(urlBox, OnUrlPaste);
            startButton = MakeButton("下载", "2DBE6C", "4FCE86", "21A25A");
            startButton.Margin = new Thickness(10, 0, 0, 0);
            startButton.MinHeight = 44;
            startButton.VerticalAlignment = VerticalAlignment.Stretch;
            AutomationProperties.SetAutomationId(startButton, "DownloadButton");
            startButton.Click += delegate { StartDownload(); };
            Grid.SetColumn(startButton, 1);
            urlRow.Children.Add(startButton);
            Grid.SetRow(urlRow, 2);
            root.Children.Add(urlRow);

            // folder is managed in Settings; keep an internal text box for the current default path
            folderBox = new TextBox();
            string savedDefault = LoadCustomDefaultFolder();
            folderBox.Text = !string.IsNullOrEmpty(savedDefault) ? savedDefault : Engine.GetSystemDownloadsFolder();
            customDefaultFolder = savedDefault;
            autoOpenAfterDownload = LoadAutoOpenSetting();
            baiduCard = Engine.NormalizeBaiduCard(LoadSetting("baiducard"));
            baiduBduss = UnprotectSecret(LoadSetting("bduss"));
            baiduStoken = UnprotectSecret(LoadSetting("stoken"));
            bilibiliCookie = UnprotectSecret(LoadSetting("bilibilicookie"));
            baiduConverterBase = Engine.NormalizeBaiduConverterBase(LoadSetting("baiduserver"));
            baiduDeleteAfterDownload = LoadBaiduDeleteAfterSetting();

            // cards area
            var scroll = new ScrollViewer();
            scroll.Margin = new Thickness(0, 18, 0, 0);
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroll.Padding = new Thickness(0, 0, 6, 0);
            cardsScroll = scroll;
            var cards = new StackPanel();

            var currentCard = new Border();
            currentCard.Background = CardBg;
            currentCard.CornerRadius = new CornerRadius(14);
            currentCard.Padding = new Thickness(18, 16, 18, 14);
            currentCard.Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 2, Opacity = darkMode ? 0.35 : 0.10, Color = Colors.Black, Direction = 270 };
            var cardGrid = new Grid();
            cardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cardTitle = new TextBlock { Text = "还没有下载任务", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = TextBrush, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(cardTitle);
            cancelButton = MakeFlatButton("取消");
            cancelButton.Margin = new Thickness(8, 0, 0, 0);
            cancelButton.Padding = new Thickness(10, 4, 10, 4);
            cancelButton.FontSize = 12;
            cancelButton.Foreground = MutedBrush;
            cancelButton.IsEnabled = false;
            AutomationProperties.SetAutomationId(cancelButton, "CancelButton");
            Grid.SetColumn(cancelButton, 1);
            titleRow.Children.Add(cancelButton);
            cardGrid.Children.Add(titleRow);
            cardSubtitle = new TextBlock { Text = "粘贴链接后按回车，或点「下载」开始（支持同时下载多个）", FontSize = 11.5, Foreground = MutedBrush, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetRow(cardSubtitle, 1);
            cardGrid.Children.Add(cardSubtitle);
            progress = new ProgressStrip(darkMode);
            progress.Margin = new Thickness(0, 12, 0, 0);
            Grid.SetRow(progress, 2);
            cardGrid.Children.Add(progress);
            statusText = new TextBlock { Text = "就绪", FontSize = 12, Foreground = MutedBrush, Margin = new Thickness(0, 8, 0, 0) };
            Grid.SetRow(statusText, 3);
            cardGrid.Children.Add(statusText);
            currentCard.Child = cardGrid;
            idleCard = currentCard;
            cards.Children.Add(idleCard);

            activePanel = new StackPanel();
            cards.Children.Add(activePanel);

            historyPanel = new StackPanel();
            historyPanel.Margin = new Thickness(0, 14, 0, 0);
            cards.Children.Add(historyPanel);
            scroll.Content = cards;
            Grid.SetRow(scroll, 3);
            root.Children.Add(scroll);

            // log (hidden by default)
            logFrame = MakeField(true, out logBox);
            logFrame.Margin = new Thickness(0, 14, 0, 0);
            logFrame.Visibility = Visibility.Collapsed;
            Grid.SetRow(logFrame, 4);
            root.Children.Add(logFrame);

            // bottom bar
            var bottom = new Grid();
            bottom.Margin = new Thickness(0, 14, 0, 0);
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            downloadCountText = new TextBlock { Text = "0 个下载", FontSize = 12, Foreground = MutedBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(downloadCountText, 1);
            bottom.Children.Add(downloadCountText);
            var rightBar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var leftBar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            Button logButton = MakeFlatButton("日志");
            AutomationProperties.SetAutomationId(logButton, "LogToggleButton");
            logButton.Click += delegate { ToggleLog(); };
            leftBar.Children.Add(logButton);
            Grid.SetColumn(leftBar, 0);
            bottom.Children.Add(leftBar);
            openButton = MakeFlatButton("打开文件夹");
            openButton.IsEnabled = false;
            AutomationProperties.SetAutomationId(openButton, "OpenFolderButton");
            openButton.Click += delegate { OpenFolder(); };
            rightBar.Children.Add(openButton);
            Button clearButton = MakeFlatButton("清除记录");
            AutomationProperties.SetAutomationId(clearButton, "ClearHistoryButton");
            clearButton.Click += delegate { ClearHistory(); };
            rightBar.Children.Add(clearButton);
            Grid.SetColumn(rightBar, 2);
            bottom.Children.Add(rightBar);
            Grid.SetRow(bottom, 5);
            root.Children.Add(bottom);

            var rootBorder = new Border();
            rootBorder.Background = WindowBg;
            rootBorder.BorderBrush = LineBrush;
            rootBorder.BorderThickness = new Thickness(1);
            rootBorder.Child = root;
            Content = rootBorder;
            Loaded += delegate { urlBox.Focus(); };
            Closing += OnClosing;
            speedTimer = new DispatcherTimer();
            speedTimer.Interval = TimeSpan.FromSeconds(1);
            speedTimer.Tick += delegate { UpdateTaskSpeeds(); };
            speedTimer.Start();
            Closed += delegate { if (speedTimer != null) speedTimer.Stop(); };
        }

        private static SolidColorBrush Solid(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        private static bool IsLightColor(string hex)
        {
            try
            {
                Color c = (Color)ColorConverter.ConvertFromString("#" + hex);
                return (c.R + c.G + c.B) / 3 > 170;
            }
            catch { return false; }
        }

        private string HoverBgHex { get { return darkMode ? "#2A2F3A" : "#E9ECF0"; } }
        private string PressBgHex { get { return darkMode ? "#333A47" : "#DFE3E9"; } }
        private string MenuHoverHex { get { return darkMode ? "#2F3542" : "#EEF1F4"; } }
        private string MenuPressHex { get { return darkMode ? "#383F4E" : "#E2E6EB"; } }
        private string NeutralButtonBase { get { return darkMode ? "2B313C" : "E9EBEF"; } }
        private string NeutralButtonHover { get { return darkMode ? "353C49" : "DDE1E7"; } }
        private string NeutralButtonPress { get { return darkMode ? "3E4654" : "D0D5DD"; } }

        private static void ApplyRoundedCorners(Window window)
        {
            window.SourceInitialized += delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(window).Handle;
                    int preference = DWMWCP_ROUND;
                    DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
                }
                catch { }
            };
        }

        private static void PrepareCustomDialog(Window dialog)
        {
            dialog.WindowStyle = WindowStyle.None;
            dialog.ResizeMode = ResizeMode.NoResize;
            var chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.ResizeBorderThickness = new Thickness(0);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.CornerRadius = new CornerRadius(0);
            chrome.UseAeroCaptionButtons = false;
            WindowChrome.SetWindowChrome(dialog, chrome);
            ApplyRoundedCorners(dialog);
        }

        private FrameworkElement BuildDialogTitleStrip(Window dialog, string closeAutomationId)
        {
            var strip = new Grid();
            strip.Height = 28;
            strip.Background = WindowBg;
            var lights = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            Button closeLight = MakeTrafficLight("×", "#FF5F57", "#4D0000", "关闭", closeAutomationId, delegate { dialog.Close(); });
            lights.Children.Add(closeLight);
            strip.Children.Add(lights);
            strip.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { dialog.DragMove(); } catch { }
                }
            };
            return strip;
        }

        private Border WrapDialogContent(UIElement content)
        {
            var shell = new Border();
            shell.Background = WindowBg;
            shell.BorderBrush = LineBrush;
            shell.BorderThickness = new Thickness(1);
            shell.Child = content;
            return shell;
        }

        private CheckBox MakeCheckBox(string text)
        {
            var check = new CheckBox();
            check.Content = text;
            check.Foreground = TextBrush;
            check.FontSize = 12.5;
            check.Cursor = Cursors.Hand;
            check.VerticalAlignment = VerticalAlignment.Center;
            string xaml = CheckBoxTemplate
                .Replace("__CHECK_BG__", darkMode ? "#1C212B" : "#FFFFFF")
                .Replace("__CHECK_BORDER__", darkMode ? "#3A4250" : "#C8CDD6")
                .Replace("__CHECK_HOVER__", darkMode ? "#566072" : "#8E97A5");
            check.Template = (ControlTemplate)XamlReader.Parse(xaml);
            return check;
        }

        private Button MakeGhostButton(string glyph)
        {
            var button = new Button();
            button.Content = new TextBlock { Text = glyph, Foreground = MutedBrush, FontSize = 20 };
            button.Width = 34;
            button.Height = 30;
            button.Padding = new Thickness(0);
            button.Cursor = Cursors.Hand;
            button.BorderThickness = new Thickness(0);
            button.Background = Brushes.Transparent;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.VerticalContentAlignment = VerticalAlignment.Center;
            string xaml = GhostButtonTemplate.Replace("__HOVER__", HoverBgHex).Replace("__PRESS__", PressBgHex);
            button.Template = (ControlTemplate)XamlReader.Parse(xaml);
            return button;
        }

        private static Button MakeTrafficLight(string glyph, string colorHex, string glyphColorHex, string name, string id, RoutedEventHandler onClick)
        {
            var button = new Button();
            button.Width = 14;
            button.Height = 14;
            button.Padding = new Thickness(0);
            button.Cursor = Cursors.Hand;
            button.BorderThickness = new Thickness(0);
            button.Background = Brushes.Transparent;
            button.Content = new TextBlock { Text = glyph, FontSize = 9, FontWeight = FontWeights.Bold, Foreground = Solid(glyphColorHex), FontFamily = new FontFamily("Segoe UI Symbol") };
            AutomationProperties.SetName(button, name);
            AutomationProperties.SetAutomationId(button, id);
            button.Template = (ControlTemplate)XamlReader.Parse(TrafficLightTemplate.Replace("__COLOR__", colorHex));
            button.Click += onClick;
            return button;
        }

        private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                e.Handled = true;
                return;
            }
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private void ToggleMaximize()
        {
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            else WindowState = WindowState.Maximized;
        }

        private Button MakeFlatButton(string text)
        {
            var button = new Button();
            button.Content = text;
            button.Foreground = TextBrush;
            button.FontSize = 12.5;
            button.Cursor = Cursors.Hand;
            button.BorderThickness = new Thickness(0);
            button.Background = Brushes.Transparent;
            button.Padding = new Thickness(11, 7, 11, 7);
            string xaml = FlatButtonTemplate.Replace("__HOVER__", HoverBgHex).Replace("__PRESS__", PressBgHex);
            button.Template = (ControlTemplate)XamlReader.Parse(xaml);
            return button;
        }

        private Button MakeSettingsNavButton(string text, string automationId, string name)
        {
            var button = new Button();
            button.Content = text;
            button.FontSize = 13.5;
            button.Cursor = Cursors.Hand;
            button.BorderThickness = new Thickness(0);
            button.Background = Brushes.Transparent;
            button.Foreground = TextBrush;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Padding = new Thickness(12, 9, 12, 9);
            button.Margin = new Thickness(0, 0, 0, 4);
            string xaml = SettingsNavTemplate.Replace("__NAV_HOVER__", HoverBgHex).Replace("__NAV_PRESS__", PressBgHex);
            button.Template = (ControlTemplate)XamlReader.Parse(xaml);
            AutomationProperties.SetAutomationId(button, automationId);
            AutomationProperties.SetName(button, name);
            return button;
        }

        private Button MakeMenuRow(string text, RoutedEventHandler onClick)
        {
            var button = new Button();
            button.Content = text;
            button.Foreground = TextBrush;
            button.FontSize = 13;
            button.Cursor = Cursors.Hand;
            button.BorderThickness = new Thickness(0);
            button.Background = Brushes.Transparent;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Padding = new Thickness(14, 8, 28, 8);
            string xaml = MenuRowTemplate.Replace("__MENU_HOVER__", MenuHoverHex).Replace("__MENU_PRESS__", MenuPressHex);
            button.Template = (ControlTemplate)XamlReader.Parse(xaml);
            button.Click += onClick;
            return button;
        }

        private void ShowAppMenu()
        {
            if (appMenuPopup == null)
            {
                var panel = new StackPanel();
                panel.MinWidth = 136;
                Button themeRow = MakeMenuRow(darkMode ? "深色模式  ✓" : "深色模式", delegate { appMenuPopup.IsOpen = false; ToggleDarkMode(); });
                AutomationProperties.SetAutomationId(themeRow, "ThemeMenuItem");
                AutomationProperties.SetName(themeRow, "深色模式");
                panel.Children.Add(themeRow);
                panel.Children.Add(MakeMenuRow("设置…", delegate { appMenuPopup.IsOpen = false; ShowSettingsDialog(); }));
                panel.Children.Add(MakeMenuRow("关于…", delegate { appMenuPopup.IsOpen = false; ShowAboutDialog(); }));
                var border = new Border();
                border.Background = CardBg;
                border.BorderBrush = LineBrush;
                border.BorderThickness = new Thickness(1);
                border.CornerRadius = new CornerRadius(10);
                border.Padding = new Thickness(4);
                border.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = darkMode ? 0.5 : 0.16, Color = Colors.Black, Direction = 270 };
                border.Child = panel;
                appMenuPopup = new Popup();
                appMenuPopup.AllowsTransparency = true;
                appMenuPopup.StaysOpen = false;
                appMenuPopup.PopupAnimation = PopupAnimation.Fade;
                appMenuPopup.PlacementTarget = menuButton;
                appMenuPopup.Placement = PlacementMode.Bottom;
                appMenuPopup.VerticalOffset = 4;
                appMenuPopup.Child = border;
                appMenuPopup.Opened += delegate
                {
                    var child = appMenuPopup.Child as FrameworkElement;
                    if (child != null && menuButton != null)
                    {
                        appMenuPopup.HorizontalOffset = -(child.ActualWidth - menuButton.ActualWidth);
                    }
                };
            }
            appMenuPopup.IsOpen = true;
        }

        private void ToggleDarkMode()
        {
            if (activeTasks.Count > 0)
            {
                MessageBox.Show(this, "下载中，完成后再切换深色模式。", "捕风", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            darkMode = !darkMode;
            PersistSettings();
            RestartWindow();
        }

        private void RestartWindow()
        {
            try
            {
                var next = new MainWindow();
                next.WindowStartupLocation = WindowStartupLocation.Manual;
                next.Left = Left;
                next.Top = Top;
                next.Width = Width;
                next.Height = Height;
                if (WindowState == WindowState.Maximized) next.WindowState = WindowState.Maximized;
                Application.Current.MainWindow = next;
                next.Show();
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "切换深色模式失败：" + ex.Message, "捕风", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ShowSettingsDialog()
        {
            var dialog = new Window();
            dialog.Title = "设置";
            dialog.Width = 760;
            dialog.Height = 560;
            dialog.ResizeMode = ResizeMode.NoResize;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dialog.Owner = this;
            dialog.ShowInTaskbar = false;
            dialog.Background = WindowBg;
            dialog.Foreground = TextBrush;
            dialog.FontFamily = new FontFamily("Segoe UI");
            dialog.UseLayoutRounding = true;
            dialog.SnapsToDevicePixels = true;
            dialog.Icon = Icon;
            PrepareCustomDialog(dialog);

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var sidebar = new Border();
            sidebar.Background = CardBg;
            sidebar.BorderBrush = LineBrush;
            sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
            var sidebarPanel = new StackPanel();
            sidebarPanel.Margin = new Thickness(18, 22, 14, 18);
            var title = new TextBlock { Text = "设置", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = TextBrush, Margin = new Thickness(0, 0, 0, 16) };
            sidebarPanel.Children.Add(title);
            Button generalNav = MakeSettingsNavButton("通用", "SettingsNavGeneral", "通用");
            Button bilibiliNav = MakeSettingsNavButton("哔哩哔哩", "SettingsNavBilibili", "哔哩哔哩");
            Button baiduNav = MakeSettingsNavButton("百度网盘", "SettingsNavBaidu", "百度网盘");
            sidebarPanel.Children.Add(generalNav);
            sidebarPanel.Children.Add(bilibiliNav);
            sidebarPanel.Children.Add(baiduNav);
            sidebar.Child = sidebarPanel;
            Grid.SetColumn(sidebar, 0);
            root.Children.Add(sidebar);

            var content = new Grid();
            content.Margin = new Thickness(28, 22, 24, 18);
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var pageTitle = new TextBlock { Text = "通用", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = TextBrush };
            Grid.SetRow(pageTitle, 0);
            content.Children.Add(pageTitle);

            var generalPanel = new StackPanel();
            Grid.SetRow(generalPanel, 1);
            content.Children.Add(generalPanel);

            var pathLabel = new TextBlock { Text = "默认下载路径", FontSize = 12, Foreground = MutedBrush, Margin = new Thickness(0, 16, 0, 6) };
            generalPanel.Children.Add(pathLabel);

            var pathRow = new Grid();
            pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Border pathFrame;
            TextBox pathBox;
            pathFrame = MakeField(false, out pathBox);
            pathBox.Text = !string.IsNullOrEmpty(customDefaultFolder) ? customDefaultFolder : Engine.GetSystemDownloadsFolder();
            pathRow.Children.Add(pathFrame);
            Button browse = MakeButton("选择…", NeutralButtonBase, NeutralButtonHover, NeutralButtonPress);
            browse.Margin = new Thickness(8, 0, 0, 0);
            browse.Click += delegate { PickFolderInto(dialog, pathBox); };
            Grid.SetColumn(browse, 1);
            pathRow.Children.Add(browse);
            generalPanel.Children.Add(pathRow);

            var resetRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            Button resetButton = MakeButton("恢复系统默认", NeutralButtonBase, NeutralButtonHover, NeutralButtonPress);
            resetButton.Click += delegate { pathBox.Text = Engine.GetSystemDownloadsFolder(); };
            resetRow.Children.Add(resetButton);
            generalPanel.Children.Add(resetRow);

            CheckBox autoOpenBox = MakeCheckBox("下载完成后自动打开文件夹");
            autoOpenBox.IsChecked = autoOpenAfterDownload;
            autoOpenBox.Margin = new Thickness(0, 16, 0, 0);
            generalPanel.Children.Add(autoOpenBox);

            var bilibiliPanel = new StackPanel();
            bilibiliPanel.Visibility = Visibility.Collapsed;
            Grid.SetRow(bilibiliPanel, 1);
            content.Children.Add(bilibiliPanel);

            TextBox biliBox = null;
            Button biliQrButton = MakeButton("扫码登录哔哩哔哩", NeutralButtonBase, NeutralButtonHover, NeutralButtonPress);
            biliQrButton.FontSize = 13;
            AutomationProperties.SetAutomationId(biliQrButton, "BilibiliLoginButton");
            biliQrButton.Click += delegate
            {
                string cookie = ShowBilibiliLoginDialog(dialog);
                if (!string.IsNullOrEmpty(cookie))
                {
                    biliBox.Text = cookie;
                    biliBox.ToolTip = "B 站扫码登录成功，点「保存」生效。";
                }
            };
            bilibiliPanel.Children.Add(biliQrButton);
            var biliQrHint = new TextBlock
            {
                Text = "用手机上的哔哩哔哩 App 扫一扫，手机确认即可登录。B 站 1080P 需要登录，4K/1080P 高码率需要会员；不登录最高 480P。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            bilibiliPanel.Children.Add(biliQrHint);

            var biliLabel = new TextBlock { Text = "Bilibili Cookie（扫码后自动填入，也可手动粘贴）", FontSize = 12, Foreground = MutedBrush, Margin = new Thickness(0, 18, 0, 6) };
            bilibiliPanel.Children.Add(biliLabel);
            Border biliFrame;
            biliFrame = MakeField(false, out biliBox);
            biliBox.FontSize = 12;
            biliBox.Text = bilibiliCookie ?? "";
            biliBox.ToolTip = "扫码后会填入 Cookie；也可以从浏览器复制 SESSDATA=...; bili_jct=...; DedeUserID=... 整段粘贴。";
            bilibiliPanel.Children.Add(biliFrame);
            var biliHint = new TextBlock
            {
                Text = "Cookie 只在本机交给 yt-dlp 使用；扫码成功后仍要点设置窗的「保存」。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            };
            bilibiliPanel.Children.Add(biliHint);

            var baiduPanel = new StackPanel();
            baiduPanel.Visibility = Visibility.Collapsed;
            Grid.SetRow(baiduPanel, 1);
            content.Children.Add(baiduPanel);

            var serverLabel = new TextBlock { Text = "转换卡服务器地址", FontSize = 12, Foreground = MutedBrush, Margin = new Thickness(0, 16, 0, 6) };
            baiduPanel.Children.Add(serverLabel);

            Border serverFrame;
            TextBox serverBox;
            serverFrame = MakeField(false, out serverBox);
            serverBox.FontSize = 12;
            serverBox.Text = baiduConverterBase;
            AutomationProperties.SetAutomationId(serverBox, "BaiduServerBox");
            baiduPanel.Children.Add(serverFrame);

            var cardLabel = new TextBlock { Text = "转换卡（卡密）", FontSize = 12, Foreground = MutedBrush, Margin = new Thickness(0, 12, 0, 6) };
            baiduPanel.Children.Add(cardLabel);

            Border cardFrame;
            TextBox cardBox;
            cardFrame = MakeField(false, out cardBox);
            cardBox.FontSize = 13;
            cardBox.Text = baiduCard ?? "";
            AutomationProperties.SetAutomationId(cardBox, "BaiduCardBox");
            baiduPanel.Children.Add(cardFrame);

            var cookieLabel = new TextBlock { Text = "百度登录 Cookie（需含 BDUSS、STOKEN）", FontSize = 12, Foreground = MutedBrush, Margin = new Thickness(0, 12, 0, 6) };
            baiduPanel.Children.Add(cookieLabel);

            Border cookieFrame;
            TextBox cookieBox;
            cookieFrame = MakeField(false, out cookieBox);
            cookieBox.FontSize = 12;
            AutomationProperties.SetAutomationId(cookieBox, "BaiduCookieBox");
            if (!string.IsNullOrEmpty(baiduBduss) || !string.IsNullOrEmpty(baiduStoken))
            {
                cookieBox.Text = "BDUSS=" + baiduBduss + "; STOKEN=" + baiduStoken;
            }
            baiduPanel.Children.Add(cookieFrame);

            var loginRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            loginRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            loginRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var loginButtons = new StackPanel { Orientation = Orientation.Horizontal };
            Button loginButton = MakeButton("登录百度网盘", NeutralButtonBase, NeutralButtonHover, NeutralButtonPress);
            loginButton.FontSize = 12;
            AutomationProperties.SetAutomationId(loginButton, "BaiduLoginButton");
            AutomationProperties.SetName(loginButton, "登录百度网盘");
            loginButtons.Children.Add(loginButton);
            Button logoutButton = MakeButton("退出登录", NeutralButtonBase, NeutralButtonHover, NeutralButtonPress);
            logoutButton.FontSize = 12;
            logoutButton.Margin = new Thickness(8, 0, 0, 0);
            logoutButton.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(logoutButton, "BaiduLogoutButton");
            AutomationProperties.SetName(logoutButton, "退出登录");
            loginButtons.Children.Add(logoutButton);
            loginRow.Children.Add(loginButtons);
            TextBlock loginHint = new TextBlock
            {
                Text = "用百度网盘 App 扫码登录，成功后自动填入上方",
                FontSize = 11,
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(10, 0, 0, 0)
            };
            Grid.SetColumn(loginHint, 1);
            loginRow.Children.Add(loginHint);
            baiduPanel.Children.Add(loginRow);

            Action refreshBaiduLoginUi = delegate
            {
                string text = (cookieBox.Text ?? "").Trim();
                string currentBduss;
                string currentStoken;
                bool hasValidCookie = Engine.TryParseBaiduCookie(text, out currentBduss, out currentStoken);
                bool hasSaved = !string.IsNullOrEmpty(baiduBduss) && !string.IsNullOrEmpty(baiduStoken);
                bool matchesSaved = hasValidCookie && hasSaved
                    && string.Equals(currentBduss, baiduBduss, StringComparison.Ordinal)
                    && string.Equals(currentStoken, baiduStoken, StringComparison.Ordinal);
                logoutButton.Visibility = (hasValidCookie || hasSaved) ? Visibility.Visible : Visibility.Collapsed;
                if (matchesSaved)
                {
                    loginHint.Text = "已登录（Cookie 已保存）";
                    loginHint.Foreground = SuccessBrush;
                }
                else if (hasValidCookie)
                {
                    loginHint.Text = "Cookie 已填入，点「保存」生效";
                    loginHint.Foreground = SuccessBrush;
                }
                else if (hasSaved)
                {
                    loginHint.Text = "已登录（Cookie 已保存）；上方修改将在保存后生效";
                    loginHint.Foreground = SuccessBrush;
                }
                else
                {
                    loginHint.Text = "用百度网盘 App 扫码登录，成功后自动填入上方";
                    loginHint.Foreground = MutedBrush;
                }
            };
            cookieBox.TextChanged += delegate { refreshBaiduLoginUi(); };
            loginButton.Click += delegate
            {
                string cookie = ShowBaiduLoginDialog(dialog);
                if (!string.IsNullOrEmpty(cookie))
                {
                    cookieBox.Text = cookie;
                    cookieBox.CaretIndex = cookieBox.Text.Length;
                    string newBduss;
                    string newStoken;
                    if (Engine.TryParseBaiduCookie(cookie, out newBduss, out newStoken))
                    {
                        baiduBduss = newBduss;
                        baiduStoken = newStoken;
                        PersistSettings();
                        refreshBaiduLoginUi();
                        loginHint.Text = "登录成功，Cookie 已保存";
                        loginHint.Foreground = SuccessBrush;
                    }
                }
            };
            logoutButton.Click += delegate
            {
                cookieBox.Text = "";
                baiduBduss = "";
                baiduStoken = "";
                PersistSettings();
                refreshBaiduLoginUi();
                loginHint.Text = "已退出登录，Cookie 已从本机清除";
                loginHint.Foreground = MutedBrush;
                logoutButton.Visibility = Visibility.Collapsed;
            };

            var cookieHelp = new TextBlock
            {
                Text = "转换卡绑定的百度账号要和这里登录的百度账号一致。\n也可以手动粘贴 Cookie：浏览器登录 pan.baidu.com 后，按 F12 → Application → Cookies，复制含 BDUSS 和 STOKEN 的整段内容。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            baiduPanel.Children.Add(cookieHelp);

            CheckBox deleteAfterBox = MakeCheckBox("下载完成后自动从网盘删除文件/文件夹");
            deleteAfterBox.IsChecked = baiduDeleteAfterDownload;
            deleteAfterBox.Margin = new Thickness(0, 14, 0, 0);
            AutomationProperties.SetAutomationId(deleteAfterBox, "BaiduDeleteAfterCheck");
            AutomationProperties.SetName(deleteAfterBox, "下载完成后自动从网盘删除文件/文件夹");
            baiduPanel.Children.Add(deleteAfterBox);

            SolidColorBrush selectedNavBg = Solid(darkMode ? "#1F3528" : "#E4F5EB");
            Action<string> showPage = delegate(string page)
            {
                bool general = page == "general";
                bool bili = page == "bilibili";
                generalPanel.Visibility = general ? Visibility.Visible : Visibility.Collapsed;
                bilibiliPanel.Visibility = bili ? Visibility.Visible : Visibility.Collapsed;
                baiduPanel.Visibility = (!general && !bili) ? Visibility.Visible : Visibility.Collapsed;
                pageTitle.Text = general ? "通用" : (bili ? "哔哩哔哩" : "百度网盘");
                generalNav.Background = general ? selectedNavBg : Brushes.Transparent;
                generalNav.Foreground = general ? SuccessBrush : TextBrush;
                generalNav.FontWeight = general ? FontWeights.SemiBold : FontWeights.Normal;
                bilibiliNav.Background = bili ? selectedNavBg : Brushes.Transparent;
                bilibiliNav.Foreground = bili ? SuccessBrush : TextBrush;
                bilibiliNav.FontWeight = bili ? FontWeights.SemiBold : FontWeights.Normal;
                baiduNav.Background = (!general && !bili) ? selectedNavBg : Brushes.Transparent;
                baiduNav.Foreground = (!general && !bili) ? SuccessBrush : TextBrush;
                baiduNav.FontWeight = (!general && !bili) ? FontWeights.SemiBold : FontWeights.Normal;
            };
            generalNav.Click += delegate { showPage("general"); };
            bilibiliNav.Click += delegate { showPage("bilibili"); };
            baiduNav.Click += delegate { showPage("baidu"); };
            showPage("general");
            refreshBaiduLoginUi();

            TextBlock savedHint = new TextBlock
            {
                Text = "",
                FontSize = 11,
                Foreground = SuccessBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            var savedHintTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            savedHintTimer.Tick += delegate
            {
                savedHintTimer.Stop();
                savedHint.Text = "";
            };
            var bottomRow = new Grid { Margin = new Thickness(0, 20, 0, 0) };
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bottomRow.Children.Add(savedHint);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button cancelButton2 = MakeButton("取消", NeutralButtonBase, NeutralButtonHover, NeutralButtonPress);
            cancelButton2.Click += delegate { dialog.Close(); };
            Button saveButton = MakeButton("保存", "2DBE6C", "4FCE86", "21A25A");
            saveButton.Margin = new Thickness(8, 0, 0, 0);
            saveButton.Click += delegate
            {
                string folder = (pathBox.Text ?? "").Trim().Trim('"');
                try
                {
                    if (folder.Length == 0) throw new InvalidOperationException("请选择默认下载文件夹。");
                    folder = Path.GetFullPath(folder);
                    Directory.CreateDirectory(folder);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(dialog, "默认下载路径不可用：" + ex.Message, "设置", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                string system = Engine.GetSystemDownloadsFolder();
                try { system = Path.GetFullPath(system); } catch { }
                bool useSystem = string.Equals(folder.TrimEnd('\\'), system.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                string newCard = Engine.NormalizeBaiduCard((cardBox.Text ?? "").Trim());
                string newServer;
                string serverError;
                if (!Engine.TryNormalizeBaiduConverterBase(serverBox.Text, out newServer, out serverError))
                {
                    MessageBox.Show(dialog, serverError, "设置", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                serverBox.Text = newServer;
                string cookieText = (cookieBox.Text ?? "").Trim();
                string newBduss = "";
                string newStoken = "";
                if (cookieText.Length > 0 && !Engine.TryParseBaiduCookie(cookieText, out newBduss, out newStoken))
                {
                    MessageBox.Show(dialog, "百度登录 Cookie 需要同时包含 BDUSS 和 STOKEN。可以粘贴整段 Cookie，或 \"BDUSS=...; STOKEN=...\" 这样的内容。", "设置", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                string biliText = (biliBox.Text ?? "").Trim();
                if (biliText.Length > 0 && biliText.IndexOf("SESSDATA=", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    MessageBox.Show(dialog, "Bilibili Cookie 至少需要包含 SESSDATA=...。可以留空；留空时最高只能下 480P。", "设置", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                bilibiliCookie = biliText;
                autoOpenAfterDownload = autoOpenBox.IsChecked == true;
                baiduDeleteAfterDownload = deleteAfterBox.IsChecked == true;
                baiduCard = newCard;
                baiduConverterBase = newServer;
                baiduBduss = newBduss;
                baiduStoken = newStoken;
                if (useSystem)
                {
                    customDefaultFolder = null;
                    folderBox.Text = system;
                }
                else
                {
                    customDefaultFolder = folder;
                    folderBox.Text = folder;
                }
                PersistSettings();
                statusText.Text = "设置已保存";
                statusText.Foreground = MutedBrush;
                refreshBaiduLoginUi();
                savedHint.Text = "已保存";
                savedHintTimer.Stop();
                savedHintTimer.Start();
            };
            buttons.Children.Add(cancelButton2);
            buttons.Children.Add(saveButton);
            Grid.SetColumn(buttons, 1);
            bottomRow.Children.Add(buttons);
            Grid.SetRow(bottomRow, 2);
            content.Children.Add(bottomRow);
            dialog.Closed += delegate { savedHintTimer.Stop(); };

            Grid.SetColumn(content, 1);
            root.Children.Add(content);

            var windowRoot = new Grid();
            windowRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            windowRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            FrameworkElement titleStrip = BuildDialogTitleStrip(dialog, "SettingsCloseButton");
            Grid.SetRow(titleStrip, 0);
            windowRoot.Children.Add(titleStrip);
            Grid.SetRow(root, 1);
            windowRoot.Children.Add(root);
            dialog.Content = WrapDialogContent(windowRoot);
            dialog.ShowDialog();
        }

        private void ShowAboutDialog()
        {
            var dialog = new Window();
            dialog.Title = "关于";
            dialog.Width = 520;
            dialog.Height = 400;
            dialog.ResizeMode = ResizeMode.NoResize;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dialog.Owner = this;
            dialog.ShowInTaskbar = false;
            dialog.Background = WindowBg;
            dialog.Foreground = TextBrush;
            dialog.FontFamily = new FontFamily("Segoe UI");
            dialog.UseLayoutRounding = true;
            dialog.SnapsToDevicePixels = true;
            dialog.Icon = Icon;
            PrepareCustomDialog(dialog);

            var root = new Grid();
            root.Margin = new Thickness(24, 22, 24, 18);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
            var aboutBrand = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            aboutBrand.Children.Add(new TextBlock { Text = "捕风", FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = TextBrush });
            aboutBrand.Children.Add(new TextBlock { Text = "WindCatch", FontSize = 13, Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(9, 0, 0, 4) });
            panel.Children.Add(aboutBrand);
            panel.Children.Add(new TextBlock { Text = "版本 " + AppVersion + " · Windows 视频下载器", FontSize = 13, Foreground = MutedBrush, Margin = new Thickness(0, 4, 0, 0), TextAlignment = TextAlignment.Center });
            string[] lines =
            {
                "直链媒体 → curl　·　HLS 流 → FFmpeg　·　网页站点 → yt-dlp　·　抖音/小红书视频图文 → 专用解析",
                "百度网盘 → 转换卡转存到我的网盘 → 用 BDUSS/STOKEN 从我的网盘下载（支持文件夹队列）",
                "内核：WindCatch Core 0.1.0（Rust）　·　界面：WPF / .NET Framework 4.8",
                "内置工具：curl 8.8.0　·　FFmpeg 9.1 essentials　·　yt-dlp 2026.12.12",
                "本软件仅供交流学习，请于下载后24h内删除。"
            };
            foreach (string line in lines)
            {
                panel.Children.Add(new TextBlock { Text = line, FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 14, 0, 0) });
            }
            Grid.SetRow(panel, 0);
            root.Children.Add(panel);

            Button ok = MakeButton("确定", "2DBE6C", "4FCE86", "21A25A");
            ok.HorizontalAlignment = HorizontalAlignment.Right;
            ok.Click += delegate { dialog.Close(); };
            Grid.SetRow(ok, 2);
            root.Children.Add(ok);

            var windowRoot = new Grid();
            windowRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            windowRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            FrameworkElement titleStrip = BuildDialogTitleStrip(dialog, "AboutCloseButton");
            Grid.SetRow(titleStrip, 0);
            windowRoot.Children.Add(titleStrip);
            Grid.SetRow(root, 1);
            windowRoot.Children.Add(root);
            dialog.Content = WrapDialogContent(windowRoot);
            dialog.ShowDialog();
        }

        private void PickFolderInto(Window owner, TextBox target)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "选择文件夹";
                string current = (target.Text ?? "").Trim();
                try { current = Path.GetFullPath(current); } catch { }
                while (!string.IsNullOrEmpty(current) && !Directory.Exists(current))
                {
                    current = Path.GetDirectoryName(current);
                }
                if (!string.IsNullOrEmpty(current)) dialog.SelectedPath = current;
                if (dialog.ShowDialog(new WindowOwner(owner)) == System.Windows.Forms.DialogResult.OK)
                {
                    target.Text = dialog.SelectedPath;
                }
            }
        }

        private Button MakeButton(string text, string baseColor, string hoverColor, string pressColor)
        {
            var button = new Button();
            button.Content = text;
            button.Foreground = IsLightColor(baseColor) ? TextBrush : Brushes.White;
            button.FontSize = 13;
            button.FontWeight = FontWeights.SemiBold;
            button.Cursor = Cursors.Hand;
            button.BorderThickness = new Thickness(0);
            string baseHex = "#" + baseColor;
            button.Background = Solid(baseHex);
            string xaml = ButtonTemplate.Replace("__BASE__", baseHex).Replace("__HOVER__", "#" + hoverColor).Replace("__PRESS__", "#" + pressColor);
            button.Template = (ControlTemplate)XamlReader.Parse(xaml);
            return button;
        }

        private Border MakeField(bool multiline, out TextBox box)
        {
            box = new TextBox();
            box.Background = Brushes.Transparent;
            box.Foreground = TextBrush;
            box.BorderThickness = new Thickness(0);
            box.FontSize = 14;
            box.Padding = new Thickness(11, 8, 11, 8);
            box.MinHeight = 38;
            box.CaretBrush = TextBrush;
            box.SelectionBrush = AccentBrush;
            box.SelectionOpacity = 0.35;
            box.VerticalContentAlignment = VerticalAlignment.Center;
            if (multiline)
            {
                box.AcceptsReturn = true;
                box.IsReadOnly = true;
                box.IsReadOnlyCaretVisible = false;
                box.FontFamily = new FontFamily("Consolas");
                box.FontSize = 11.5;
                box.Padding = new Thickness(12);
                box.VerticalContentAlignment = VerticalAlignment.Top;
                box.TextWrapping = TextWrapping.NoWrap;
                box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                box.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            }
            var frame = new Border();
            frame.Background = FieldBg;
            frame.BorderBrush = LineBrush;
            frame.BorderThickness = new Thickness(1);
            frame.CornerRadius = new CornerRadius(10);
            frame.Child = box;
            if (!multiline)
            {
                box.GotFocus += delegate { frame.BorderBrush = AccentBrush; };
                box.LostFocus += delegate { frame.BorderBrush = LineBrush; };
            }
            return frame;
        }

        private Border BuildActiveTaskCard(DownloadTask task)
        {
            var card = new Border();
            card.Background = CardBg;
            card.CornerRadius = new CornerRadius(14);
            card.Padding = new Thickness(18, 16, 18, 14);
            card.Margin = new Thickness(0, 0, 0, 10);
            card.Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 2, Opacity = darkMode ? 0.35 : 0.10, Color = Colors.Black, Direction = 270 };
            AutomationProperties.SetAutomationId(card, "TaskCard" + task.Number);
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            task.TitleText = new TextBlock { Text = task.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = TextBrush, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(task.TitleText);
            Button cancel = MakeFlatButton("取消");
            cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.Padding = new Thickness(10, 4, 10, 4);
            cancel.FontSize = 12;
            cancel.Foreground = MutedBrush;
            AutomationProperties.SetAutomationId(cancel, "TaskCancelButton" + task.Number);
            cancel.Click += delegate { CancelTask(task); };
            task.CancelButton = cancel;
            Grid.SetColumn(cancel, 1);
            titleRow.Children.Add(cancel);
            grid.Children.Add(titleRow);
            task.SubtitleText = new TextBlock { Text = task.Subtitle, FontSize = 11.5, Foreground = MutedBrush, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetRow(task.SubtitleText, 1);
            grid.Children.Add(task.SubtitleText);
            task.Progress = new ProgressStrip(darkMode);
            task.Progress.Margin = new Thickness(0, 12, 0, 0);
            Grid.SetRow(task.Progress, 2);
            grid.Children.Add(task.Progress);
            var statusRow = new Grid();
            statusRow.Margin = new Thickness(0, 8, 0, 0);
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            task.StatusText = new TextBlock { Text = "准备中…", FontSize = 12, Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            statusRow.Children.Add(task.StatusText);
            task.SpeedText = new TextBlock
            {
                Text = "",
                FontSize = 11,
                Foreground = MutedBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Right,
                MinWidth = 78,
                Margin = new Thickness(12, 0, 0, 0)
            };
            AutomationProperties.SetAutomationId(task.SpeedText, "TaskSpeed" + task.Number);
            Grid.SetColumn(task.SpeedText, 1);
            statusRow.Children.Add(task.SpeedText);
            Grid.SetRow(statusRow, 3);
            grid.Children.Add(statusRow);
            card.Child = grid;
            return card;
        }

        private DownloadTask AddTask(string rawText, string url, string folder, bool isBaidu, bool isDouyin, bool isXiaohongshu)
        {
            if (activeTasks.Count == 0) logBox.Clear();
            var task = new DownloadTask();
            task.Id = Guid.NewGuid().ToString("N");
            task.Number = ++taskSequence;
            task.Stage = TaskStage.Preparing;
            task.SourceUrl = url;
            task.Folder = folder;
            task.RawText = rawText;
            if (isBaidu)
            {
                task.Title = "百度网盘";
                task.LogName = "百度网盘";
            }
            else if (isDouyin)
            {
                task.Title = "抖音";
                task.LogName = "抖音";
            }
            else if (isXiaohongshu)
            {
                task.Title = "小红书";
                task.LogName = "小红书";
            }
            else
            {
                try
                {
                    Uri uri = new Uri(url);
                    task.Title = string.IsNullOrEmpty(uri.Host) ? url : uri.Host;
                }
                catch { task.Title = url; }
                task.LogName = task.Title;
            }
            task.Subtitle = url;
            task.Card = BuildActiveTaskCard(task);
            activeTasks.Insert(0, task);
            activePanel.Children.Insert(0, task.Card);
            UpdateCardVisibility();
            UpdateDownloadCount();
            try { if (cardsScroll != null) cardsScroll.ScrollToTop(); } catch { }
            return task;
        }

        private void UpdateCardVisibility()
        {
            if (idleCard == null) return;
            bool showIdle = activeTasks.Count == 0 && historyPanel.Children.Count == 0;
            idleCard.Visibility = showIdle ? Visibility.Visible : Visibility.Collapsed;
        }

        private void AddHistoryRecord(DownloadTask task, string outcome)
        {
            Border card = BuildHistoryCard(task.Title, task.Subtitle, outcome);
            historyPanel.Children.Insert(0, card);
            while (historyPanel.Children.Count > 30)
            {
                historyPanel.Children.RemoveAt(historyPanel.Children.Count - 1);
            }
        }

        private Border BuildHistoryCard(string title, string subtitle, string outcome)
        {
            var card = new Border();
            card.Background = CardBg;
            card.BorderBrush = LineBrush;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(16, 12, 16, 12);
            card.Margin = new Thickness(0, 0, 0, 10);
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = title ?? "", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = TextBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(new TextBlock { Text = subtitle ?? "", FontSize = 11, Foreground = MutedBrush, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            Brush color = MutedBrush;
            if (!string.IsNullOrEmpty(outcome))
            {
                if (outcome.StartsWith("下载完成")) color = SuccessBrush;
                else if (outcome.StartsWith("下载失败") || outcome.StartsWith("解析失败")) color = ErrorBrush;
            }
            panel.Children.Add(new TextBlock { Text = outcome ?? "", FontSize = 11, Foreground = color, Margin = new Thickness(0, 6, 0, 0) });
            card.Child = panel;
            return card;
        }

        private void UpdateDownloadCount()
        {
            if (downloadCountText == null) return;
            int count = activeTasks.Count + historyPanel.Children.Count;
            downloadCountText.Text = count + " 个下载";
        }

        private void ClearHistory()
        {
            historyPanel.Children.Clear();
            lastSavedPath = null;
            openButton.IsEnabled = false;
            if (activeTasks.Count == 0)
            {
                logBox.Clear();
                progress.Reset();
                cardTitle.Text = "还没有下载任务";
                cardSubtitle.Text = "粘贴链接后按回车，或点「下载」开始（支持同时下载多个）";
                statusText.Text = "就绪";
                statusText.Foreground = MutedBrush;
            }
            UpdateCardVisibility();
            UpdateDownloadCount();
        }

        private void ToggleLog()
        {
            if (logFrame.Visibility == Visibility.Visible)
            {
                logFrame.Visibility = Visibility.Collapsed;
            }
            else
            {
                logFrame.Visibility = Visibility.Visible;
                logBox.ScrollToEnd();
            }
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
            return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00") + " GB";
        }

        private void StartDownload()
        {
            string raw = (urlBox.Text ?? "").Trim();
            bool isBaidu = Engine.IsBaiduShareText(raw);
            string url;
            if (isBaidu)
            {
                url = Engine.ExtractUrl(raw);
                if (string.IsNullOrEmpty(url)) url = raw;
                if (string.IsNullOrEmpty(baiduCard) || string.IsNullOrEmpty(baiduConverterBase) || string.IsNullOrEmpty(baiduBduss) || string.IsNullOrEmpty(baiduStoken))
                {
                    MessageBox.Show(this, "百度网盘下载需要先在「⋯ → 设置…」里填写转换卡服务器地址、转换卡和百度登录 Cookie（BDUSS/STOKEN）。", "捕风", MessageBoxButton.OK, MessageBoxImage.Information);
                    urlBox.Focus();
                    return;
                }
            }
            else
            {
                url = Engine.ExtractUrl(raw);
                if (url == null) url = raw;
                if (!string.Equals(url, raw, StringComparison.Ordinal))
                {
                    urlBox.Text = url;
                    urlBox.CaretIndex = url.Length;
                }
                string error = Engine.ValidateUrl(url);
                if (error != null)
                {
                    MessageBox.Show(this, error, "捕风", MessageBoxButton.OK, MessageBoxImage.Warning);
                    urlBox.Focus();
                    return;
                }
            }
            string folder = (folderBox.Text ?? "").Trim().Trim('"');
            if (folder.Length == 0)
            {
                MessageBox.Show(this, "请选择保存文件夹。", "捕风", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                folder = Path.GetFullPath(folder);
                Directory.CreateDirectory(folder);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存文件夹不可用：" + ex.Message, "捕风", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            folderBox.Text = folder;
            bool isDouyin = Engine.IsDouyinUrl(url);
            bool isXiaohongshu = Engine.IsXiaohongshuUrl(url);
            if ((isDouyin || isXiaohongshu) && !File.Exists(Engine.ToolPath("curl.exe")))
            {
                MessageBox.Show(this, "缺少内置工具：" + Engine.ToolPath("curl.exe"), "捕风", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            DownloadTask task = AddTask(raw, url, folder, isBaidu, isDouyin, isXiaohongshu);
            if (isBaidu)
            {
                StartBaiduDownload(task);
                return;
            }
            if (isXiaohongshu)
            {
                StartXiaohongshuTask(task);
                return;
            }
            if (isDouyin)
            {
                StartDouyinTask(task);
                return;
            }

            if (DownloadRunner.IsBilibiliUrl(url))
            {
                string biliResolved = DownloadRunner.ResolveBilibiliShortLink(url);
                if (!string.IsNullOrEmpty(biliResolved)) url = biliResolved;
            }
            DownloadPlan plan;
            try { plan = Engine.CreatePlan(url, folder); }
            catch (Exception ex)
            {
                FinishTask(task, "下载失败", null, ex.Message, false, false, "下载失败：");
                return;
            }
            if (DownloadRunner.IsBilibiliUrl(url) && !string.IsNullOrEmpty(bilibiliCookie))
            {
                try { DownloadRunner.ConfigureBilibiliDirect(plan, bilibiliCookie); }
                catch (Exception ex)
                {
                    FinishTask(task, "下载失败", null, "Bilibili Cookie 配置失败：" + ex.Message, false, false, "下载失败：");
                    return;
                }
            }
            LaunchTask(task, plan);
        }

        private void StartXiaohongshuTask(DownloadTask task)
        {
            task.Stage = TaskStage.Resolving;
            task.ResolveCancelled = false;
            task.Progress.SetIndeterminate();
            task.StatusText.Text = "正在解析小红书作品…";
            task.StatusText.Foreground = MutedBrush;
            AppendTaskLog(task, "链接：" + task.SourceUrl);
            AppendTaskLog(task, "正在解析小红书分享页…");
            string capturedUrl = task.SourceUrl;
            Task.Factory.StartNew(delegate
            {
                XiaohongshuResult result;
                try { result = Engine.ResolveXiaohongshu(capturedUrl); }
                catch (Exception ex)
                {
                    result = new XiaohongshuResult();
                    result.Error = ex.Message;
                }
                Action done = delegate { OnXiaohongshuResolved(task, result); };
                try { Dispatcher.BeginInvoke(done); } catch { }
            });
        }

        private void OnXiaohongshuResolved(DownloadTask task, XiaohongshuResult result)
        {
            if (!activeTasks.Contains(task)) return;
            if (task.ResolveCancelled)
            {
                FinishTask(task, "已取消", null, null, false, true, null);
                return;
            }
            if (result == null || !string.IsNullOrEmpty(result.Error))
            {
                string message = result != null && !string.IsNullOrEmpty(result.Error) ? result.Error : "小红书解析失败。";
                FinishTask(task, "解析失败", null, message, false, false, "小红书链接解析失败：");
                return;
            }
            DownloadPlan plan;
            try { plan = Engine.CreateXiaohongshuPlan(task.SourceUrl, task.Folder, result); }
            catch (Exception ex)
            {
                FinishTask(task, "解析失败", null, ex.Message, false, false, "小红书链接解析失败：");
                return;
            }
            LaunchTask(task, plan);
        }

        private void StartDouyinTask(DownloadTask task)
        {
            task.Stage = TaskStage.Resolving;
            task.ResolveCancelled = false;
            task.Progress.SetIndeterminate();
            task.StatusText.Text = "正在解析抖音作品…";
            task.StatusText.Foreground = MutedBrush;
            AppendTaskLog(task, "链接：" + task.SourceUrl);
            AppendTaskLog(task, "正在解析抖音分享页…");
            string capturedUrl = task.SourceUrl;
            Task.Factory.StartNew(delegate
            {
                DouyinResult result;
                try { result = Engine.ResolveDouyin(capturedUrl); }
                catch (Exception ex)
                {
                    result = new DouyinResult();
                    result.Error = ex.Message;
                }
                Action done = delegate { OnDouyinResolved(task, result); };
                try { Dispatcher.BeginInvoke(done); } catch { }
            });
        }

        private void OnDouyinResolved(DownloadTask task, DouyinResult result)
        {
            if (!activeTasks.Contains(task)) return;
            if (task.ResolveCancelled)
            {
                FinishTask(task, "已取消", null, null, false, true, null);
                return;
            }
            if (result == null || !string.IsNullOrEmpty(result.Error))
            {
                string message = result != null && !string.IsNullOrEmpty(result.Error) ? result.Error : "抖音解析失败。";
                FinishTask(task, "解析失败", null, message, false, false, "抖音链接解析失败：");
                return;
            }
            DownloadPlan plan;
            try { plan = Engine.CreateDouyinPlan(task.SourceUrl, task.Folder, result); }
            catch (Exception ex)
            {
                FinishTask(task, "解析失败", null, ex.Message, false, false, "抖音链接解析失败：");
                return;
            }
            LaunchTask(task, plan);
        }

        private void StartBaiduDownload(DownloadTask task)
        {
            task.Stage = TaskStage.Resolving;
            task.ResolveCancelled = false;
            task.Progress.SetIndeterminate();
            task.Subtitle = "正在用转换卡保存到你的网盘…";
            task.SubtitleText.Text = task.Subtitle;
            task.StatusText.Text = "正在转存到百度网盘…";
            task.StatusText.Foreground = MutedBrush;
            AppendTaskLog(task, "正在用转换卡转存到你的百度网盘…");
            AppendTaskLog(task, "转换服务：" + baiduConverterBase);
            string capturedRaw = task.RawText;
            string capturedFolder = task.Folder;
            string capturedCard = baiduCard;
            string capturedBduss = baiduBduss;
            string capturedStoken = baiduStoken;
            string capturedConverter = baiduConverterBase;
            Task.Factory.StartNew(delegate
            {
                BaiduResolveResult result;
                try { result = Engine.ResolveBaiduShare(capturedRaw, capturedCard, capturedBduss, capturedStoken, capturedConverter); }
                catch (Exception ex)
                {
                    result = new BaiduResolveResult();
                    result.Error = ex.Message;
                }
                Action done = delegate { OnBaiduResolved(task, capturedFolder, capturedBduss, capturedStoken, result); };
                try { Dispatcher.BeginInvoke(done); } catch { }
            });
        }

        private void OnBaiduResolved(DownloadTask task, string folder, string bduss, string stoken, BaiduResolveResult result)
        {
            if (!activeTasks.Contains(task)) return;
            if (task.ResolveCancelled)
            {
                FinishTask(task, "已取消", null, null, false, true, null);
                return;
            }
            if (result == null || !string.IsNullOrEmpty(result.Error))
            {
                string message = result != null && !string.IsNullOrEmpty(result.Error) ? result.Error : "百度网盘处理失败。";
                if (result != null && result.TargetPaths != null && result.TargetPaths.Count > 0)
                {
                    foreach (string targetPath in result.TargetPaths)
                    {
                        AppendTaskLog(task, "已转存到你的百度网盘：" + targetPath);
                    }
                    if (result.TargetPaths.Count > 1)
                    {
                        task.Title = "百度网盘 · " + result.TargetPaths.Count + " 个文件";
                        task.TitleText.Text = task.Title;
                    }
                    else
                    {
                        string target = result.TargetPaths[0].Replace('\\', '/');
                        int slash = target.LastIndexOf('/');
                        if (slash >= 0 && slash < target.Length - 1)
                        {
                            task.Title = target.Substring(slash + 1);
                            task.TitleText.Text = task.Title;
                        }
                    }
                    FinishTask(task, "下载失败", null, message, false, false, "百度网盘：");
                }
                else
                {
                    FinishTask(task, "解析失败", null, message, false, false, "百度网盘：");
                }
                return;
            }
            if (result.TargetPaths != null)
            {
                foreach (string targetPath in result.TargetPaths)
                {
                    AppendTaskLog(task, "已转存到你的百度网盘：" + targetPath);
                }
                task.BaiduTargetPaths = new List<string>(result.TargetPaths);
            }
            task.BaiduBduss = bduss;
            task.BaiduStoken = stoken;
            task.BaiduCleanup = baiduDeleteAfterDownload;
            DownloadPlan plan;
            try { plan = Engine.CreateBaiduPlan(result, folder, bduss, stoken); }
            catch (Exception ex)
            {
                FinishTask(task, "下载失败", null, ex.Message, false, false, "百度网盘：");
                return;
            }
            LaunchTask(task, plan);
        }

        private void LaunchTask(DownloadTask task, DownloadPlan plan)
        {
            if (task.Cancelling)
            {
                FinishTask(task, "已取消", null, null, false, true, null);
                return;
            }
            task.Plan = plan;
            task.Stage = TaskStage.Downloading;
            task.SavedPath = null;
            task.ReportedSpeed = null;
            task.ReportedSpeedAtUtc = DateTime.MinValue;
            task.SpeedHasSample = false;
            task.SpeedSampleBytes = 0;
            task.SpeedSampleAtUtc = DateTime.MinValue;
            if (task.SpeedText != null) task.SpeedText.Text = "";
            if (!plan.IsWebpage)
            {
                if (plan.IsBaiduFolder && plan.BaiduFolderItems != null)
                {
                    foreach (BaiduFolderItem folderItem in plan.BaiduFolderItems) Engine.ReserveOutputPath(folderItem.OutputPath);
                }
                else if (plan.IsImagePost && plan.ImageOutputPaths != null)
                {
                    foreach (string imageOutput in plan.ImageOutputPaths) Engine.ReserveOutputPath(imageOutput);
                    if (plan.LiveVideoOutputPaths != null)
                    {
                        foreach (string liveOutput in plan.LiveVideoOutputPaths) Engine.ReserveOutputPath(liveOutput);
                    }
                }
                else
                {
                    Engine.ReserveOutputPath(plan.OutputPath);
                }
            }
            task.Progress.Reset();
            if (plan.IsHls || plan.IsImagePost) task.Progress.SetIndeterminate(); else task.Progress.SetDeterminate(0);
            task.StatusText.Foreground = MutedBrush;
            if (plan.CustomCurl)
            {
                task.StatusText.Text = plan.IsBaiduFolder ? (plan.IsBaiduBatch ? "正在下载多个文件…" : "正在下载文件夹…") : (plan.IsImagePost ? "正在下载图片…" : "正在下载…");
                if (!string.IsNullOrEmpty(plan.DisplayTitle))
                {
                    task.Title = plan.DisplayTitle;
                    if (!string.IsNullOrEmpty(plan.DisplaySubtitle)) task.Subtitle = plan.DisplaySubtitle;
                }
                else
                {
                    if (!string.IsNullOrEmpty(plan.LogNote) && plan.LogNote.StartsWith("抖音作品："))
                    {
                        task.Title = plan.LogNote.Substring("抖音作品：".Length).Trim();
                    }
                    task.Subtitle = "抖音 · " + plan.Url;
                }
            }
            else if (plan.IsWebpage)
            {
                task.StatusText.Text = "正在解析页面…";
                try { task.Title = new Uri(plan.Url).Host; } catch { }
                task.Subtitle = plan.Url;
            }
            else
            {
                task.StatusText.Text = plan.IsHls ? "正在处理 HLS 流…" : "正在下载…";
                task.Title = Path.GetFileName(plan.OutputPath);
                task.Subtitle = (plan.IsHls ? "HLS 流 · " : "直链 · ") + plan.Url;
            }
            task.TitleText.Text = task.Title;
            task.SubtitleText.Text = task.Subtitle;
            AppendTaskLog(task, "链接：" + plan.Url);
            if (!string.IsNullOrEmpty(plan.LogNote)) AppendTaskLog(task, plan.LogNote);
            if (plan.IsImagePost)
            {
                AppendTaskLog(task, "保存到：" + plan.Folder + "（" + plan.ImageCount + " 张图片"
                    + (plan.LiveVideoCount > 0 ? "，" + plan.LiveVideoCount + " 个实况" : "") + "）");
            }
            else if (plan.IsBaiduFolder)
            {
                AppendTaskLog(task, "保存到：" + plan.LocalFolder + "（" + plan.BaiduFolderItems.Count + " 个文件）");
            }
            else
            {
                AppendTaskLog(task, "保存到：" + (plan.IsWebpage ? plan.Folder : plan.OutputPath));
            }

            var r = new DownloadRunner();
            task.Runner = r;
            r.Progress += delegate(DownloadProgress update) { OnRunnerProgress(task, update); };
            r.Completed += delegate(DownloadResult result) { OnRunnerCompleted(task, result); };
            try
            {
                r.Start(plan);
            }
            catch (Exception ex)
            {
                FinishTask(task, "下载失败", null, ex.Message, false, false, "无法启动下载：");
            }
        }

        private void CancelTask(DownloadTask task)
        {
            if (task == null || task.Cancelling || task.Stage == TaskStage.Finished || task.Stage == TaskStage.CleaningUp) return;
            task.Cancelling = true;
            if (task.CancelButton != null) task.CancelButton.IsEnabled = false;
            if (task.StatusText != null)
            {
                task.StatusText.Text = "正在取消…";
                task.StatusText.Foreground = MutedBrush;
            }
            if (task.SpeedText != null) task.SpeedText.Text = "";
            if (task.Stage == TaskStage.Resolving)
            {
                task.ResolveCancelled = true;
                return;
            }
            if (task.Stage == TaskStage.Downloading)
            {
                DownloadRunner r = task.Runner;
                if (r != null)
                {
                    try { r.Cancel(); } catch { }
                }
            }
        }

        private void FinishTask(DownloadTask task, string outcome, string savedPath, string message, bool success, bool cancelled, string errorPrefix)
        {
            if (task == null || task.Stage == TaskStage.Finished) return;
            if (!activeTasks.Remove(task)) return;
            task.Stage = TaskStage.Finished;
            task.Outcome = outcome;
            if (task.Plan != null && !task.Plan.IsWebpage)
            {
                if (task.Plan.IsBaiduFolder && task.Plan.BaiduFolderItems != null)
                {
                    foreach (BaiduFolderItem folderItem in task.Plan.BaiduFolderItems) Engine.ReleaseOutputPath(folderItem.OutputPath);
                }
                else if (task.Plan.IsImagePost && task.Plan.ImageOutputPaths != null)
                {
                    foreach (string imageOutput in task.Plan.ImageOutputPaths) Engine.ReleaseOutputPath(imageOutput);
                    if (task.Plan.LiveVideoOutputPaths != null)
                    {
                        foreach (string liveOutput in task.Plan.LiveVideoOutputPaths) Engine.ReleaseOutputPath(liveOutput);
                    }
                }
                else
                {
                    Engine.ReleaseOutputPath(task.Plan.OutputPath);
                }
            }
            if (task.CancelButton != null) task.CancelButton.IsEnabled = false;
            if (activePanel != null && task.Card != null) activePanel.Children.Remove(task.Card);
            if (success)
            {
                if (!string.IsNullOrEmpty(savedPath)) task.SavedPath = savedPath;
                if (!string.IsNullOrEmpty(task.SavedPath)) lastSavedPath = task.SavedPath;
                task.Progress.SetDeterminate(100);
                if (task.Plan != null && task.Plan.IsBaiduFolder)
                {
                    if (!string.IsNullOrEmpty(task.Plan.DisplayTitle)) task.Title = task.Plan.DisplayTitle;
                    long folderSize = 0;
                    if (task.Plan.BaiduFolderItems != null)
                    {
                        foreach (BaiduFolderItem folderItem in task.Plan.BaiduFolderItems)
                        {
                            try { if (File.Exists(folderItem.OutputPath)) folderSize += new FileInfo(folderItem.OutputPath).Length; } catch { }
                        }
                    }
                    if (task.Plan.IsBaiduBatch)
                    {
                        task.Subtitle = "百度网盘 · " + task.Plan.BaiduFolderItems.Count + " 个文件"
                            + (folderSize > 0 ? " · " + FormatSize(folderSize) : "");
                    }
                    else
                    {
                        task.Subtitle = "百度网盘 · 文件夹 · " + task.Plan.BaiduFolderItems.Count + " 个文件"
                            + (folderSize > 0 ? " · " + FormatSize(folderSize) : "");
                    }
                    if (task.TitleText != null) task.TitleText.Text = task.Title;
                    if (task.SubtitleText != null) task.SubtitleText.Text = task.Subtitle;
                    task.StatusText.Text = "下载完成";
                    task.StatusText.Foreground = SuccessBrush;
                    AppendTaskLog(task, "下载完成：共 " + task.Plan.BaiduFolderItems.Count + " 个文件，保存在 " + task.Plan.LocalFolder);
                }
                else if (task.Plan != null && task.Plan.IsImagePost)
                {
                    if (!string.IsNullOrEmpty(task.Plan.DisplayTitle)) task.Title = task.Plan.DisplayTitle;
                    long totalSize = 0;
                    if (task.Plan.ImageOutputPaths != null)
                    {
                        foreach (string imagePath in task.Plan.ImageOutputPaths)
                        {
                            try { if (File.Exists(imagePath)) totalSize += new FileInfo(imagePath).Length; } catch { }
                        }
                    }
                    if (task.Plan.LiveVideoOutputPaths != null)
                    {
                        foreach (string livePath in task.Plan.LiveVideoOutputPaths)
                        {
                            try { if (File.Exists(livePath)) totalSize += new FileInfo(livePath).Length; } catch { }
                        }
                    }
                    task.Subtitle = (string.IsNullOrEmpty(task.Plan.DisplaySubtitle)
                        ? "图文 · " + task.Plan.ImageCount + " 张" : task.Plan.DisplaySubtitle)
                        + (totalSize > 0 ? " · " + FormatSize(totalSize) : "");
                    if (task.SubtitleText != null) task.SubtitleText.Text = task.Subtitle;
                    if (task.TitleText != null) task.TitleText.Text = task.Title;
                    task.StatusText.Text = "下载完成";
                    task.StatusText.Foreground = SuccessBrush;
                    AppendTaskLog(task, "下载完成：" + (string.IsNullOrEmpty(task.Plan.DisplaySubtitle)
                        ? "共 " + task.Plan.ImageCount + " 张图片"
                        : task.Plan.DisplaySubtitle) + "，保存在 " + task.Plan.Folder);
                }
                else
                {
                    string name = string.IsNullOrEmpty(task.SavedPath) ? "" : Path.GetFileName(task.SavedPath);
                    if (name.Length > 0) task.Title = name;
                    string host = "";
                    try { if (!string.IsNullOrEmpty(task.SourceUrl)) host = new Uri(task.SourceUrl).Host; } catch { }
                    string size = "";
                    try { if (!string.IsNullOrEmpty(task.SavedPath) && File.Exists(task.SavedPath)) size = FormatSize(new FileInfo(task.SavedPath).Length); } catch { }
                    if (host.Length > 0 || size.Length > 0)
                    {
                        task.Subtitle = host + (host.Length > 0 && size.Length > 0 ? " · " : "") + size;
                    }
                    if (task.TitleText != null) task.TitleText.Text = task.Title;
                    if (task.SubtitleText != null) task.SubtitleText.Text = task.Subtitle;
                    task.StatusText.Text = "下载完成";
                    task.StatusText.Foreground = SuccessBrush;
                    AppendTaskLog(task, string.IsNullOrEmpty(task.SavedPath) ? "下载完成。" : "下载完成：" + task.SavedPath);
                }
                openButton.IsEnabled = true;
            }
            else if (cancelled)
            {
                task.Progress.Reset();
                task.StatusText.Text = "已取消";
                task.StatusText.Foreground = MutedBrush;
                AppendTaskLog(task, "已取消。");
            }
            else
            {
                task.Progress.Reset();
                task.StatusText.Text = outcome;
                task.StatusText.Foreground = ErrorBrush;
                if (!string.IsNullOrEmpty(message)) AppendTaskLog(task, "失败：" + message);
            }
            AddHistoryRecord(task, outcome);
            UpdateCardVisibility();
            UpdateDownloadCount();
            if (!success && !cancelled && !string.IsNullOrEmpty(message))
            {
                MessageBox.Show(this, (errorPrefix ?? "") + message, "捕风", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            if (success && autoOpenAfterDownload)
            {
                try { OpenFolder(); } catch { }
            }
        }

        private void OnUrlPaste(object sender, DataObjectPastingEventArgs e)
        {
            try
            {
                if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText)) return;
                string text = e.DataObject.GetData(DataFormats.UnicodeText) as string;
                if (Engine.IsBaiduShareText(text))
                {
                    e.CancelCommand();
                    string baiduText = Engine.NormalizeBaiduShareText(text);
                    urlBox.Text = baiduText;
                    urlBox.CaretIndex = baiduText.Length;
                    if (activeTasks.Count == 0 && historyPanel.Children.Count == 0)
                    {
                        statusText.Text = "已识别百度网盘分享（含提取码）";
                        statusText.Foreground = MutedBrush;
                    }
                    return;
                }
                string url = Engine.ExtractUrl(text);
                if (string.IsNullOrEmpty(url)) return;
                e.CancelCommand();
                urlBox.Text = url;
                urlBox.CaretIndex = url.Length;
                if (activeTasks.Count == 0 && historyPanel.Children.Count == 0)
                {
                    statusText.Text = "已从文本中提取链接";
                    statusText.Foreground = MutedBrush;
                }
            }
            catch { }
        }

        private void OnRunnerProgress(DownloadTask task, DownloadProgress update)
        {
            Action apply = delegate { ApplyTaskProgress(task, update); };
            try { Dispatcher.BeginInvoke(apply); } catch { }
        }

        private void ApplyTaskProgress(DownloadTask task, DownloadProgress update)
        {
            if (task == null || task.Stage == TaskStage.Finished) return;
            if (!activeTasks.Contains(task)) return;
            if (!string.IsNullOrEmpty(update.SavedPath)) task.SavedPath = update.SavedPath;
            bool imagePost = task.Plan != null && task.Plan.IsImagePost;
            if (update.Percent.HasValue && !imagePost)
            {
                task.Progress.SetDeterminate(update.Percent.Value);
                string status = "下载中… " + ((int)Math.Round(update.Percent.Value)) + "%";
                if (update.BatchCount > 0 && update.BatchIndex > 0)
                {
                    status += "（" + update.BatchIndex + "/" + update.BatchCount + "）";
                }
                task.StatusText.Text = status;
                task.StatusText.Foreground = MutedBrush;
            }
            if (!string.IsNullOrEmpty(update.Line))
            {
                double parsedSpeed;
                if (TryParseLineSpeed(update.Line, out parsedSpeed))
                {
                    task.ReportedSpeed = parsedSpeed;
                    task.ReportedSpeedAtUtc = DateTime.UtcNow;
                }
                AppendTaskLog(task, update.Line);
            }
        }

        private static bool TryParseLineSpeed(string line, out double bytesPerSecond)
        {
            bytesPerSecond = 0;
            if (string.IsNullOrEmpty(line)) return false;
            Match match = SpeedRegex.Match(line);
            if (!match.Success) return false;
            double value;
            if (!double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
            if (value < 0) return false;
            string unit = match.Groups[2].Value.ToUpperInvariant();
            double factor = 1;
            if (unit.StartsWith("T")) factor = 1024.0 * 1024 * 1024 * 1024;
            else if (unit.StartsWith("G")) factor = 1024.0 * 1024 * 1024;
            else if (unit.StartsWith("M")) factor = 1024.0 * 1024;
            else if (unit.StartsWith("K")) factor = 1024;
            bytesPerSecond = value * factor;
            return true;
        }

        private static string FormatSpeed(double bytesPerSecond)
        {
            if (double.IsNaN(bytesPerSecond) || double.IsInfinity(bytesPerSecond) || bytesPerSecond < 0) return "";
            if (bytesPerSecond < 1024) return bytesPerSecond.ToString("0", CultureInfo.InvariantCulture) + " B/s";
            if (bytesPerSecond < 1024 * 1024) return (bytesPerSecond / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB/s";
            if (bytesPerSecond < 1024L * 1024 * 1024) return (bytesPerSecond / (1024.0 * 1024)).ToString("0.0", CultureInfo.InvariantCulture) + " MB/s";
            return (bytesPerSecond / (1024.0 * 1024 * 1024)).ToString("0.00", CultureInfo.InvariantCulture) + " GB/s";
        }

        private void UpdateTaskSpeeds()
        {
            DateTime now = DateTime.UtcNow;
            foreach (DownloadTask task in activeTasks)
            {
                if (task.Stage != TaskStage.Downloading || task.Plan == null)
                {
                    if (task.SpeedText != null) task.SpeedText.Text = "";
                    continue;
                }
                double? speed = null;
                if (!task.Plan.IsWebpage)
                {
                    bool exists = false;
                    long bytes = 0;
                    if (task.Plan.IsBaiduFolder && task.Plan.BaiduFolderItems != null && task.Plan.BaiduFolderItems.Count > 0)
                    {
                        foreach (BaiduFolderItem folderItem in task.Plan.BaiduFolderItems)
                        {
                            try
                            {
                                if (!File.Exists(folderItem.OutputPath)) continue;
                                long itemLength = new FileInfo(folderItem.OutputPath).Length;
                                if (itemLength > 0)
                                {
                                    exists = true;
                                    bytes += itemLength;
                                }
                            }
                            catch { }
                        }
                    }
                    else if (task.Plan.IsImagePost && task.Plan.ImageOutputPaths != null && task.Plan.ImageOutputPaths.Length > 0)
                    {
                        foreach (string imagePath in task.Plan.ImageOutputPaths)
                        {
                            try
                            {
                                if (!File.Exists(imagePath)) continue;
                                long imageLength = new FileInfo(imagePath).Length;
                                if (imageLength > 0)
                                {
                                    exists = true;
                                    bytes += imageLength;
                                }
                            }
                            catch { }
                        }
                    }
                    else
                    {
                        string path = task.Plan.OutputPath;
                        if (!string.IsNullOrEmpty(path))
                        {
                            try
                            {
                                exists = File.Exists(path);
                                if (exists) bytes = new FileInfo(path).Length;
                            }
                            catch { exists = false; }
                        }
                    }
                    if (exists)
                    {
                        if (task.SpeedHasSample)
                        {
                            double dt = (now - task.SpeedSampleAtUtc).TotalSeconds;
                            if (dt > 0.2)
                            {
                                long delta = bytes - task.SpeedSampleBytes;
                                if (delta < 0)
                                {
                                    task.SpeedHasSample = false;
                                    speed = null;
                                }
                                else
                                {
                                    speed = delta / dt;
                                }
                            }
                        }
                        task.SpeedSampleBytes = bytes;
                        task.SpeedSampleAtUtc = now;
                        task.SpeedHasSample = true;
                    }
                    else
                    {
                        task.SpeedHasSample = false;
                        task.SpeedSampleAtUtc = DateTime.MinValue;
                    }
                }
                if (!speed.HasValue && task.ReportedSpeed.HasValue && (now - task.ReportedSpeedAtUtc).TotalSeconds < 6)
                {
                    speed = task.ReportedSpeed.Value;
                }
                if (task.SpeedText != null)
                {
                    task.SpeedText.Text = speed.HasValue ? FormatSpeed(speed.Value) : "";
                }
            }
        }

        private void AppendTaskLog(DownloadTask task, string line)
        {
            if (task == null || string.IsNullOrEmpty(line)) return;
            string clean = line.Trim();
            if (clean.Length == 0) return;
            if (IsNoise(clean)) return;
            if (clean == task.LastLog) return;
            task.LastLog = clean;
            string label = string.IsNullOrEmpty(task.LogName) ? "下载" : task.LogName;
            logBox.AppendText("[" + label + "] " + clean + Environment.NewLine);
            logBox.ScrollToEnd();
        }

        private static bool IsNoise(string line)
        {
            if (line.Contains("frame=") && line.Contains("time=")) return true;
            if (line.StartsWith("#") && line.Contains("%")) return true;
            if (System.Text.RegularExpressions.Regex.IsMatch(line, @"^\d{1,3}(?:\.\d+)?%$")) return true;
            if (line.StartsWith("[download] ") && line.Contains("% of ")) return true;
            if (line.StartsWith("[download] ") && line.TrimEnd().EndsWith("%")) return true;
            if (line.IndexOf('#') >= 0)
            {
                bool bar = true;
                foreach (char c in line)
                {
                    if (c != '#' && c != '=' && c != 'O' && c != '-' && c != ' ') { bar = false; break; }
                }
                if (bar) return true;
            }
            return false;
        }

        private void OnRunnerCompleted(DownloadTask task, DownloadResult result)
        {
            Action finish = delegate { FinishRunnerTask(task, result); };
            try { Dispatcher.BeginInvoke(finish); } catch { }
        }

        private void FinishRunnerTask(DownloadTask task, DownloadResult result)
        {
            if (task == null || task.Stage == TaskStage.Finished) return;
            if (result.Cancelled)
            {
                FinishTask(task, "已取消", null, null, false, true, null);
                return;
            }
            if (result.Success)
            {
                if (task.Plan != null && task.Plan.IsBaidu && task.BaiduCleanup
                    && task.BaiduTargetPaths != null && task.BaiduTargetPaths.Count > 0
                    && !string.IsNullOrEmpty(task.BaiduBduss) && !string.IsNullOrEmpty(task.BaiduStoken))
                {
                    StartBaiduCleanup(task, result);
                    return;
                }
                FinishTask(task, "下载完成", result.SavedPath, null, true, false, null);
                return;
            }
            string message = string.IsNullOrEmpty(result.Error) ? LastMeaningfulLine(result.Output) : result.Error;
            if (string.IsNullOrEmpty(message)) message = "退出码 " + result.ExitCode;
            FinishTask(task, "下载失败", null, message, false, false, "下载失败：");
        }

        private void StartBaiduCleanup(DownloadTask task, DownloadResult result)
        {
            if (task == null || task.Stage == TaskStage.Finished) return;
            task.Stage = TaskStage.CleaningUp;
            if (task.CancelButton != null) task.CancelButton.IsEnabled = false;
            task.Progress.SetDeterminate(100);
            task.StatusText.Text = "正在从网盘删除文件…";
            task.StatusText.Foreground = MutedBrush;
            if (task.SpeedText != null) task.SpeedText.Text = "";
            List<string> targetPaths = new List<string>(task.BaiduTargetPaths);
            foreach (string targetPath in targetPaths)
            {
                AppendTaskLog(task, "正在从你的百度网盘删除：" + targetPath);
            }
            string bduss = task.BaiduBduss;
            string stoken = task.BaiduStoken;
            Task.Factory.StartNew(delegate
            {
                var deletedPaths = new List<string>();
                var failures = new List<string>();
                foreach (string targetPath in targetPaths)
                {
                    string deleteError = null;
                    bool deleted = false;
                    try { deleted = Engine.DeleteBaiduOwnFile(targetPath, bduss, stoken, out deleteError); }
                    catch (Exception ex) { deleteError = ex.Message; }
                    if (deleted) deletedPaths.Add(targetPath);
                    else failures.Add(targetPath + "：" + (string.IsNullOrEmpty(deleteError) ? "未知错误" : deleteError));
                }
                Action done = delegate { FinishBaiduCleanup(task, result, deletedPaths, failures); };
                try { Dispatcher.BeginInvoke(done); } catch { }
            });
        }

        private void FinishBaiduCleanup(DownloadTask task, DownloadResult result, List<string> deletedPaths, List<string> failures)
        {
            if (task == null || task.Stage == TaskStage.Finished) return;
            if (!activeTasks.Contains(task)) return;
            foreach (string targetPath in deletedPaths)
            {
                AppendTaskLog(task, "已从你的百度网盘删除：" + targetPath);
            }
            foreach (string failure in failures)
            {
                AppendTaskLog(task, "网盘文件删除失败：" + failure);
            }
            FinishTask(task, "下载完成", result.SavedPath, null, true, false, null);
            if (failures.Count > 0)
            {
                MessageBox.Show(this, "下载已完成，但自动删除网盘文件失败：\n" + string.Join("\n", failures.ToArray())
                    + "\n\n这些文件仍保留在你的百度网盘。", "捕风", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static string LastMeaningfulLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] lines = text.Replace("\r", "\n").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string line = lines[i].Trim();
                if (line.Length > 0) return line;
            }
            return null;
        }

        private void OpenFolder()
        {
            string folder = (folderBox.Text ?? "").Trim();
            string path = lastSavedPath;
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    Process.Start("explorer.exe", "/select,\"" + path + "\"");
                }
                else if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                {
                    Process.Start("explorer.exe", "\"" + path + "\"");
                }
                else if (Directory.Exists(folder))
                {
                    Process.Start("explorer.exe", "\"" + folder + "\"");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "捕风", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (appMenuPopup != null) appMenuPopup.IsOpen = false;
            if (activeTasks.Count == 0) return;
            MessageBoxResult answer = MessageBox.Show(this, "正在下载，确定要退出吗？", "捕风", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            foreach (DownloadTask task in activeTasks.ToArray())
            {
                if (task.Stage == TaskStage.Resolving) task.ResolveCancelled = true;
                DownloadRunner r = task.Runner;
                if (r != null)
                {
                    try { r.Cancel(); } catch { }
                }
            }
        }

        private static string SettingsFile()
        {
            return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WindCatch"), "settings.txt");
        }

        private static Dictionary<string, string> ReadSettingsFile()
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = SettingsFile();
                if (!File.Exists(path)) return values;
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    if (key.Length > 0) values[key] = value;
                }
            }
            catch { }
            return values;
        }

        private static string LoadSetting(string key)
        {
            Dictionary<string, string> values = ReadSettingsFile();
            string value;
            return values.TryGetValue(key, out value) ? value : null;
        }

        private static string LoadCustomDefaultFolder()
        {
            string value = LoadSetting("default");
            if (!string.IsNullOrEmpty(value) && Directory.Exists(value)) return value;
            return null;
        }

        private static bool LoadAutoOpenSetting()
        {
            return string.Equals(LoadSetting("autoopen"), "true", StringComparison.OrdinalIgnoreCase);
        }

        private static bool LoadBaiduDeleteAfterSetting()
        {
            return string.Equals(LoadSetting("baidudeleteafter"), "true", StringComparison.OrdinalIgnoreCase);
        }

        private static bool LoadThemeSetting()
        {
            return string.Equals(LoadSetting("theme"), "dark", StringComparison.OrdinalIgnoreCase);
        }

        private static string ProtectSecret(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(value);
                byte[] encrypted = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
                return "dpapi:" + Convert.ToBase64String(encrypted);
            }
            catch { return "plain:" + value; }
        }

        private static string UnprotectSecret(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.StartsWith("dpapi:", StringComparison.Ordinal))
            {
                try
                {
                    byte[] encrypted = Convert.FromBase64String(value.Substring(6));
                    byte[] data = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                    return Encoding.UTF8.GetString(data);
                }
                catch { return ""; }
            }
            if (value.StartsWith("plain:", StringComparison.Ordinal)) return value.Substring(6);
            return value;
        }

        private void PersistSettings()
        {
            try
            {
                string path = SettingsFile();
                if (string.IsNullOrEmpty(customDefaultFolder) && !autoOpenAfterDownload && !baiduDeleteAfterDownload && !darkMode
                    && !Engine.HasBaiduConverterBase(baiduConverterBase)
                    && string.IsNullOrEmpty(bilibiliCookie)
                    && string.IsNullOrEmpty(baiduCard) && string.IsNullOrEmpty(baiduBduss) && string.IsNullOrEmpty(baiduStoken))
                {
                    if (File.Exists(path)) File.Delete(path);
                    return;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var lines = new List<string>();
                if (!string.IsNullOrEmpty(customDefaultFolder)) lines.Add("default=" + customDefaultFolder);
                lines.Add("autoopen=" + (autoOpenAfterDownload ? "true" : "false"));
                lines.Add("baidudeleteafter=" + (baiduDeleteAfterDownload ? "true" : "false"));
                if (darkMode) lines.Add("theme=dark");
                if (!string.IsNullOrEmpty(bilibiliCookie)) lines.Add("bilibilicookie=" + ProtectSecret(bilibiliCookie));
                if (Engine.HasBaiduConverterBase(baiduConverterBase)) lines.Add("baiduserver=" + baiduConverterBase);
                if (!string.IsNullOrEmpty(baiduCard)) lines.Add("baiducard=" + baiduCard);
                if (!string.IsNullOrEmpty(baiduBduss)) lines.Add("bduss=" + ProtectSecret(baiduBduss));
                if (!string.IsNullOrEmpty(baiduStoken)) lines.Add("stoken=" + ProtectSecret(baiduStoken));
                File.WriteAllText(path, string.Join("\n", lines.ToArray()) + "\n", new UTF8Encoding(false));
            }
            catch { }
        }

        private sealed class WindowOwner : System.Windows.Forms.IWin32Window
        {
            private readonly IntPtr handle;
            public WindowOwner(Window window)
            {
                handle = new WindowInteropHelper(window).Handle;
            }
            public IntPtr Handle { get { return handle; } }
        }
    }
}
