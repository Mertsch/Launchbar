using Launchbar.Properties;
using Microsoft.Win32;
using System.ComponentModel;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WpfScreenHelper;

namespace Launchbar;

public sealed partial class App : Application, IDisposable
{
#if DEBUG
    private const string SingleInstanceHandleName = @"LaunchbarSingleInstance(Debug)";
#else
    private const string SingleInstanceHandleName = @"LaunchbarSingleInstance";
#endif

    #region Fields

    private static SplashScreen? splashScreen;

    private readonly EventWaitHandle singleInstanceHandle;

    private WindowBar? barLeft;

    private WindowBar? barTop;

    private WindowBar? barRight;

    private WindowBar? barBottom;

    private WindowBar? barLeftSecondary;

    private WindowBar? barTopSecondary;

    private WindowBar? barRightSecondary;

    private WindowBar? barBottomSecondary;

    private readonly Area primaryArea = new Area();

    private readonly Area secondaryArea = new Area();

    private int currentDisplayCount;

    private readonly ContextMenu contextMenu;

    #endregion

    static App()
    {
        splashScreen = new SplashScreen(@"Resources/SplashScreen.png");
        splashScreen.Show(false);
    }

    /// <summary>
    /// Create a new instance of this class and upgrade application settings if possible.
    /// </summary>
    public App()
    {
#pragma warning disable WPF0001 // We want to use fluent Design.
        this.ThemeMode = ThemeMode.System; // This adds the Fluent design resources.
#pragma warning restore WPF0001

        this.InitializeComponent();

        // Remove the design time dictionary
        if (this.Resources.MergedDictionaries.FirstOrDefault(d => d.Source.OriginalString.Equals("""Resources\Colors.xaml""", StringComparison.OrdinalIgnoreCase)) is { } designColors)
        {
            this.Resources.MergedDictionaries.Remove(designColors);
        }

        #region Make sure that only one instance of the application is running at any given time.

        this.singleInstanceHandle = new EventWaitHandle(false, EventResetMode.AutoReset, SingleInstanceHandleName, new NamedWaitHandleOptions { CurrentUserOnly = true }, out bool createdNew);
        if (!createdNew)
        {
            MessageBoxResult messageBoxResult = MessageBox.Show(Launchbar.Properties.Resources.SingleInstanceWarning,
                Launchbar.Properties.Resources.ApplicationName, MessageBoxButton.OKCancel,
                MessageBoxImage.Information);

            if (messageBoxResult is MessageBoxResult.OK)
            {
                this.singleInstanceHandle.Set(); // Signal the other instance to shut down.
            }
            else
            {
                // Close this instance
                try
                {
                    splashScreen?.Close(TimeSpan.Zero);
                }
                catch (Win32Exception) { }
                this.Shutdown();
                this.contextMenu = null!;
                return;
            }
        }

        ThreadPool.RegisterWaitForSingleObject(this.singleInstanceHandle,
            (_, _) => this.Dispatcher.Invoke(this.Shutdown),
            state: null, Timeout.Infinite, executeOnlyOnce: true);

        #endregion

        Settings setting = Settings.Default;
        if (setting.Menu is null)
        {
            setting.Upgrade();

            setting.Menu ??= Menu.CreateDefault();
        }

        setting.Menu.FillIconCacheAsync(this.Dispatcher);

        try
        {
            SystemEvents.DisplaySettingsChanged += this.displaySettingsChanged;
        }
        catch (SecurityException) { }
        this.displaySettingsChanged(null, EventArgs.Empty); // Do primary initialization.

        setting.PropertyChanged += this.settingsPropertyChanged;

        this.contextMenu = this.FindResource("ContextMenuTemplate") as ContextMenu ?? throw new InvalidOperationException("Missing 'contextMenuTemplate'.");
        this.forceContextMenuLayout();

        try
        {
            splashScreen?.Close(new TimeSpan(TimeSpan.TicksPerSecond));
        }
        catch (Win32Exception)
        {
            splashScreen?.Close(TimeSpan.Zero);
        }
        finally
        {
            splashScreen = null;
        }
    }

    #region Force context menu layout on load

    private void forceContextMenuLayout()
    {
        this.contextMenu.Visibility = Visibility.Hidden;
        this.contextMenu.Opened += this.contextMenuOpened;
        this.contextMenu.IsOpen = true;
    }

    private void contextMenuOpened(object sender, RoutedEventArgs e)
    {
        this.contextMenu.Opened -= this.contextMenuOpened;
        this.contextMenu.Closed += this.contextMenuClosed;
        this.contextMenu.IsOpen = false;
    }

    private void contextMenuClosed(object sender, RoutedEventArgs e)
    {
        this.contextMenu.Closed -= this.contextMenuClosed;
        this.contextMenu.Visibility = Visibility.Visible;
    }

    #endregion

    private void settingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case "BarLeft":
                openOrCloseBar(Dock.Left, Settings.Default.BarLeft, this.primaryArea, ref this.barLeft);
                break;
            case "BarTop":
                openOrCloseBar(Dock.Top, Settings.Default.BarTop, this.primaryArea, ref this.barTop);
                break;
            case "BarRight":
                openOrCloseBar(Dock.Right, Settings.Default.BarRight, this.primaryArea, ref this.barRight);
                break;
            case "BarBottom":
                openOrCloseBar(Dock.Bottom, Settings.Default.BarBottom, this.primaryArea, ref this.barBottom);
                break;
            case "BarLeftSecondary":
                openOrCloseBar(Dock.Left, Settings.Default.BarLeftSecondary, this.secondaryArea,
                    ref this.barLeftSecondary);
                break;
            case "BarTopSecondary":
                openOrCloseBar(Dock.Top, Settings.Default.BarTopSecondary, this.secondaryArea,
                    ref this.barTopSecondary);
                break;
            case "BarRightSecondary":
                openOrCloseBar(Dock.Right, Settings.Default.BarRightSecondary, this.secondaryArea,
                    ref this.barRightSecondary);
                break;
            case "BarBottomSecondary":
                openOrCloseBar(Dock.Bottom, Settings.Default.BarBottomSecondary, this.secondaryArea,
                    ref this.barBottomSecondary);
                break;
        }
    }

    private void displaySettingsChanged(object? sender, EventArgs e)
    {
        Screen[] screens = Screen.AllScreens.ToArray();
        int count = screens.Length;

        if (count > 0)
        {
            Rect area = screens[0].WpfWorkingArea;
            this.primaryArea.Update(area.X, area.Y, area.Width, area.Height);

            if (this.currentDisplayCount < 1)
            {
                openOrCloseBar(Dock.Left, Settings.Default.BarLeft, this.primaryArea, ref this.barLeft);
                openOrCloseBar(Dock.Top, Settings.Default.BarTop, this.primaryArea, ref this.barTop);
                openOrCloseBar(Dock.Right, Settings.Default.BarRight, this.primaryArea, ref this.barRight);
                openOrCloseBar(Dock.Bottom, Settings.Default.BarBottom, this.primaryArea, ref this.barBottom);
                this.currentDisplayCount = 1;
            }
        }
        else
        {
            openOrCloseBar(Dock.Left, false, null, ref this.barLeft);
            openOrCloseBar(Dock.Top, false, null, ref this.barTop);
            openOrCloseBar(Dock.Right, false, null, ref this.barRight);
            openOrCloseBar(Dock.Bottom, false, null, ref this.barBottom);
        }

        if (count > 1)
        {
            Rect area = screens[1].WpfWorkingArea;
            this.secondaryArea.Update(area.X, area.Y, area.Width, area.Height);

            if (this.currentDisplayCount < 2)
            {
                openOrCloseBar(Dock.Left, Settings.Default.BarLeftSecondary, this.secondaryArea, ref this.barLeftSecondary);
                openOrCloseBar(Dock.Top, Settings.Default.BarTopSecondary, this.secondaryArea, ref this.barTopSecondary);
                openOrCloseBar(Dock.Right, Settings.Default.BarRightSecondary, this.secondaryArea, ref this.barRightSecondary);
                openOrCloseBar(Dock.Bottom, Settings.Default.BarBottomSecondary, this.secondaryArea, ref this.barBottomSecondary);
                this.currentDisplayCount = 2;
            }
        }
        else
        {
            openOrCloseBar(Dock.Left, false, null, ref this.barLeftSecondary);
            openOrCloseBar(Dock.Top, false, null, ref this.barTopSecondary);
            openOrCloseBar(Dock.Right, false, null, ref this.barRightSecondary);
            openOrCloseBar(Dock.Bottom, false, null, ref this.barBottomSecondary);
        }
    }

    private static void openOrCloseBar(Dock dock, bool open, Area? area, ref WindowBar? windowBar)
    {
        if (windowBar is null && open && area is { IsActive: true })
        {
            windowBar = new WindowBar(dock, area);
            windowBar.Show();
        }
        else if (windowBar is { } && !open)
        {
            windowBar.Close();
            windowBar = null;
        }
    }

    public static void OpenOrActivateSettings()
    {
        WindowCollection wc = Current.Windows;
        lock (wc.SyncRoot!)
        {
            foreach (WindowSettings w in wc.OfType<WindowSettings>())
            {
                w.Activate();
                return;
            }
        }
        new WindowSettings().Show();
    }

    private void contextMenuKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && (e.KeyboardDevice.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            OpenOrActivateSettings();
        }
    }

    public static ContextMenu RequestContextMenu()
    {
        App app = (App)Current;
        // Detach from the current parent.
        ((FrameworkElement)app.contextMenu.Parent).ContextMenu = null;
        // Attach to this object.
        return app.contextMenu;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        base.OnExit(e);

        this.singleInstanceHandle.Dispose();
    }

    public void Dispose()
    {
        this.singleInstanceHandle.Dispose();
    }
}