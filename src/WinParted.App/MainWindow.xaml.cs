using System.Diagnostics;
using System.Reflection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using WinParted.App.Dialogs;
using WinParted.Core.Actions;
using WinParted.Core.Model;
using WinParted.Core.Operations;
using WinParted.Core.Presentation;
using WinParted.Core.Selections;

namespace WinParted.App;

public sealed partial class MainWindow : Window
{
    /// <param name="viewModel">Null when WinParted runs without administrator rights.</param>
    public MainWindow(MainViewModel? viewModel)
    {
        Vm = viewModel!;
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "WinParted.ico"));
        AppTitleBar.Loaded += (_, _) => UpdateTitleBarLayout();
        AppTitleBar.SizeChanged += (_, _) => UpdateTitleBarLayout();

        // Caption buttons (minimize, maximize, close) follow the app's theme, not the Windows one, so
        // they stay readable when the two differ (e.g. --theme dark on a light Windows).
        if (Content is FrameworkElement root)
        {
            void MatchTheme() => AppWindow.TitleBar.PreferredTheme =
                root.ActualTheme == ElementTheme.Dark ? TitleBarTheme.Dark : TitleBarTheme.Light;
            MatchTheme();
            root.ActualThemeChanged += (_, _) => MatchTheme();
        }

        // Design: minimum 1000 x 640 effective pixels. AppWindow works in physical pixels, so scale
        // by the window's DPI (e.g. 150% display scaling = 1.5).
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(1000 * scale);
            presenter.PreferredMinimumHeight = (int)(640 * scale);
        }

        // 1280 x 800 effective pixels, but never larger than 90% of the screen's work area.
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min((int)(1280 * scale), (int)(work.Width * 0.9));
        var height = Math.Min((int)(800 * scale), (int)(work.Height * 0.9));
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(work.X + ((work.Width - width) / 2), work.Y + ((work.Height - height) / 2), width, height));

        _dialogs = new DialogService(() => Content.XamlRoot);
        if (viewModel is not null)
        {
            _dialogs.TargetChanged += (_, _) => viewModel.ShowToast(Reason.Of(ReasonCode.TargetChanged).Text, ToastKind.Warning);
            viewModel.SnapshotApplied += (_, snapshot) => _dialogs.OnSnapshot(snapshot);
            viewModel.FollowUp = (kind, selection) =>
            {
                viewModel.Select(selection);
                return OpenActionSafeAsync(kind);
            };
            AppWindow.Closing += OnClosing;
            _ = LoadAsync(viewModel);
        }
    }

    /// <summary>Developer option <c>--open &lt;action&gt;</c>: opens that dialog after loading (for reviews).</summary>
    public ActionKind? OpenOnStart { get; set; }

    private async Task LoadAsync(MainViewModel viewModel)
    {
        await viewModel.RefreshAsync();

        // Update check (update-notice spec): after the first disk load, in the background, only with
        // administrator rights (or the --pretend-version developer option).
        if (App.IsElevated || UpdateService.PretendVersion is not null)
        {
            _ = CheckForUpdateAsync(viewModel);
        }

        // Dialogs need the window's content to be loaded (XamlRoot).
        while (Content.XamlRoot is null)
        {
            await Task.Delay(100);
        }

        if (OpenOnStart is { } kind)
        {
            await Task.Delay(500);
            await OpenActionSafeAsync(kind);
        }
    }

    private async Task CheckForUpdateAsync(MainViewModel viewModel)
    {
        if (await Task.Run(() => UpdateService.CheckAsync(SettingsStore.Current)) is { } update)
        {
            DispatcherQueue.TryEnqueue(() => viewModel.ShowUpdate(update));
        }
    }

    /// <summary>
    /// Reserves exactly the caption buttons' width (AppWindow reports physical pixels) and lets the
    /// pointer reach Refresh and About inside the draggable title bar.
    /// </summary>
    private void UpdateTitleBarLayout()
    {
        if (AppTitleBar.XamlRoot is not { } root)
        {
            return;
        }

        var scale = root.RasterizationScale;
        CaptionButtonsColumn.Width = new GridLength(AppWindow.TitleBar.RightInset / scale);

        var bounds = TitleButtons.TransformToVisual(null).TransformBounds(new Windows.Foundation.Rect(0, 0, TitleButtons.ActualWidth, TitleButtons.ActualHeight));
        var rect = new Windows.Graphics.RectInt32(
            (int)Math.Round(bounds.X * scale),
            (int)Math.Round(bounds.Y * scale),
            (int)Math.Round(bounds.Width * scale),
            (int)Math.Round(bounds.Height * scale));
        Microsoft.UI.Input.InputNonClientPointerSource.GetForWindowId(AppWindow.Id)
            .SetRegionRects(Microsoft.UI.Input.NonClientRegionKind.Passthrough, [rect]);
    }

    private readonly DialogService _dialogs;
    private bool _closeConfirmed;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    public MainViewModel Vm { get; }

    public bool HasViewModel => Vm is not null;

    public string TitleSubtitle => Vm is null ? "" : Vm.IsSampleMode ? "Sample disks · nothing is changed" : "Administrator";

    private void OnRefreshClick(object sender, RoutedEventArgs e) => _ = Vm.UserRefreshAsync();

    private void OnDiskSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DiskList.SelectedItem is DiskView disk && !Equals(disk, Vm.SelectedDisk))
        {
            Vm.SelectedDisk = disk;
        }
    }

    private void OnSegmentSelected(object? sender, SegmentRef? segment) => Vm.SelectSegment(segment);

    // ----- Back to the disk view (spec disk-inventory) -----

    private void OnShowDiskClick(object sender, RoutedEventArgs e) => Vm.ShowDisk();

    /// <summary>A click on the disk that is already selected shows its disk view (another disk is handled by SelectionChanged).</summary>
    private void OnDiskItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is DiskView disk && Equals(disk, Vm.SelectedDisk))
        {
            Vm.ShowDisk();
        }
    }

    /// <summary>Escape anywhere, except in an open dialog or a text field.</summary>
    private void OnEscapeInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!HasViewModel || !Vm.HasSegmentSelected || Content.XamlRoot is not { } root
            || Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Any(p => p.Child is ContentDialog)
            || Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) is TextBox)
        {
            return;
        }

        args.Handled = true;
        Vm.ShowDisk();
    }

    private void OnClearReadOnlyClick(object sender, RoutedEventArgs e) => _ = OpenActionSafeAsync(ActionKind.ClearReadOnly);

    private void OnActionsRequested(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (FindFirstButton(ActionGroups) is { } first)
            {
                first.Focus(FocusState.Keyboard);
            }
        });
    }

    private void OnActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ActionItem action })
        {
            return;
        }

        if (!action.IsEnabled)
        {
            // Disabled actions stay focusable so their reason can be read; clicking does nothing.
            return;
        }

        _ = OpenActionSafeAsync(action.Kind);
    }

    private void OnInitializeClick(object sender, RoutedEventArgs e) => _ = OpenActionSafeAsync(ActionKind.Initialize);

    private void OnBringOnlineClick(object sender, RoutedEventArgs e) => _ = OpenActionSafeAsync(ActionKind.BringOnline);

    private void OnToastActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Toast toast })
        {
            // The update notice stays until closed (View release only opens the browser).
            if (toast.Kind != ToastKind.Update)
            {
                Vm.RemoveToast(toast);
            }

            toast.Action?.Invoke();
        }
    }

    /// <summary>Opens an action without letting an unexpected error vanish silently.</summary>
    private async Task OpenActionSafeAsync(ActionKind kind)
    {
        try
        {
            await OpenActionAsync(kind);
        }
        catch (Exception ex)
        {
            App.Log($"Action {kind} failed: {ex}");
            Vm.ShowToast($"Something went wrong: {ex.Message}", ToastKind.Error);
        }
    }

    /// <summary>
    /// Opens the dialog for an action on the current selection (tasks 12.2-12.4), then runs the
    /// confirmed request and shows the failure dialog if it fails (task 12.1).
    /// </summary>
    private async Task OpenActionAsync(ActionKind kind)
    {
        if (_dialogs.IsOpen)
        {
            return;
        }

        var snapshot = Vm.Snapshot;
        var selection = Vm.CurrentSelection;
        if (kind == ActionKind.OpenInExplorer)
        {
            // No dialog and no operation (spec volume-maintenance "Open in File Explorer").
            OpenInExplorerNow();
            return;
        }

        var isDiskAction = kind is ActionKind.Initialize or ActionKind.BringOnline or ActionKind.TakeOffline or ActionKind.ClearDisk or ActionKind.ClearReadOnly;
        ActionTarget? target = isDiskAction
            ? selection.Disk is DiskId diskId ? new DiskTarget(diskId) : null
            : ActionAvailability.ToTarget(selection);

        // The same rules as the buttons: never open a dialog for an action that isn't allowed.
        if (target is null || !ActionAvailability.Evaluate(snapshot, kind, target, Vm.Runner.IsBusy).IsEnabled)
        {
            return;
        }

        var disk = snapshot.FindDisk(selection.Disk!.Value)!;
        var partition = selection.Segment is PartitionRef pr ? snapshot.FindPartition(pr.Id) : null;
        var region = selection.Segment is UnallocatedRef ur ? disk.UnallocatedSegments.FirstOrDefault(s => s.Offset == ur.Offset) : null;
        var provider = Vm.Runner.Provider;

        OperationRequest? request = kind switch
        {
            ActionKind.Initialize => await _dialogs.InitializeAsync(new InitializeDialogModel(snapshot, disk)),
            ActionKind.TakeOffline => await _dialogs.TakeOfflineAsync(new OfflineDialogModel(snapshot, disk)),
            ActionKind.BringOnline => new SetDiskOnlineRequest(new DiskTarget(disk.Id), TargetFingerprint.Of(snapshot, new DiskTarget(disk.Id))!, Online: true),
            ActionKind.ClearDisk => await _dialogs.ClearAsync(new ClearDialogModel(snapshot, disk)),
            ActionKind.ClearReadOnly => await _dialogs.ClearReadOnlyAsync(new ClearReadOnlyDialogModel(snapshot, disk)),
            ActionKind.CreatePartition when region is not null => await _dialogs.CreateAsync(new CreateDialogModel(snapshot, disk, region), snapshot.Facts),
            ActionKind.DeletePartition when partition is not null => await _dialogs.DeleteAsync(new DeleteDialogModel(snapshot, partition, disk)),
            ActionKind.FormatVolume when partition is not null => await _dialogs.FormatAsync(new FormatDialogModel(snapshot, partition, disk), provider),
            ActionKind.ShrinkVolume when partition is not null => await _dialogs.ShrinkAsync(new ShrinkDialogModel(snapshot, partition), provider),
            ActionKind.ExtendVolume when partition is not null => await _dialogs.ExtendAsync(new ExtendDialogModel(snapshot, partition, disk), provider),
            ActionKind.ChangeDriveLetter when partition is not null => await _dialogs.LetterAsync(new LetterDialogModel(snapshot, partition)),
            ActionKind.ChangeLabel when partition is not null => await _dialogs.LabelAsync(new LabelDialogModel(snapshot, partition)),
            ActionKind.CheckVolume when partition is not null => await _dialogs.CheckAsync(new CheckDialogModel(snapshot, partition)),
            ActionKind.OptimizeVolume when partition is not null => await _dialogs.OptimizeAsync(new OptimizeDialogModel(snapshot, partition, disk)),
            _ => null,
        };

        if (request is null)
        {
            return;
        }

        var result = await RunAsync(request);
        if (result.Output is CheckResult { Outcome: CheckOutcome.ErrorsNeedRepair } && request is CheckVolumeRequest check)
        {
            await OfferRepairAsync(check.Partition.Partition);
        }
    }

    private async Task<OperationResult> RunAsync(OperationRequest request)
    {
        var before = Vm.Snapshot;
        var result = await Vm.RunOperationAsync(request);
        if (result.Outcome == OperationOutcome.Failed && result.Error is { } error)
        {
            await _dialogs.ShowFailureAsync(OperationTexts.FailedTitle(before, request), error);
        }

        return result;
    }

    /// <summary>
    /// A check left errors that need the volume offline (spec volume-maintenance "Repair after a
    /// check"): Repair now opens the repair confirmation; Not now leaves a warning notification.
    /// </summary>
    private async Task OfferRepairAsync(PartitionId id)
    {
        var snapshot = Vm.Snapshot;
        if (snapshot.FindPartition(id) is not { } partition)
        {
            return;
        }

        var found = new CheckFoundErrorsDialogModel(snapshot, partition);
        if (!await _dialogs.FoundErrorsAsync(found))
        {
            Vm.ShowToast(found.NotNowMessage, ToastKind.Warning);
            return;
        }

        snapshot = Vm.Snapshot;
        var target = new PartitionTarget(id);
        if (snapshot.FindPartition(id) is not { } current
            || !ActionAvailability.Evaluate(snapshot, ActionKind.RepairVolume, target, Vm.Runner.IsBusy).IsEnabled)
        {
            return;
        }

        if (await _dialogs.RepairAsync(new RepairDialogModel(snapshot, current)) is { } repair)
        {
            await RunAsync(repair);
        }
    }

    /// <summary>Opens the selected volume's drive letter in File Explorer, which runs unelevated (design D7).</summary>
    private void OpenInExplorerNow()
    {
        var snapshot = Vm.Snapshot;
        if (ActionAvailability.ToTarget(Vm.CurrentSelection) is PartitionTarget target
            && ActionAvailability.Evaluate(snapshot, ActionKind.OpenInExplorer, target, Vm.Runner.IsBusy).IsEnabled
            && snapshot.FindPartition(target.Partition)?.DriveLetter is char letter)
        {
            Ui.OpenInExplorer(letter);
        }
    }

    /// <summary>Spec operation-execution "Close during operation".</summary>
    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!Vm.Runner.IsBusy || _closeConfirmed)
        {
            return;
        }

        args.Cancel = true;
        if (await _dialogs.ConfirmCloseWhileBusyAsync(Vm.BusyText))
        {
            _closeConfirmed = true;
            Close();
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string value } button)
        {
            Ui.CopyWithFeedback(button, value);
        }
    }

    /// <summary>
    /// Names each notification's close button in English (InfoBar's default name follows the Windows
    /// language); the update notice's is "Close update notice" (brief section 8). The button exists
    /// only once the template is applied, so this retries after the first layout pass.
    /// </summary>
    private void OnToastLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not InfoBar { Tag: Toast toast } bar)
        {
            return;
        }

        var name = Core.Text.Texts.Get(toast.Kind == ToastKind.Update ? "Update.CloseNotice" : "Dlg.Close");
        bool TryName()
        {
            if (FindNamed(bar, "CloseButton") is not Button close)
            {
                return false;
            }

            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(close, name);
            ToolTipService.SetToolTip(close, name);
            return true;
        }

        bar.ApplyTemplate();
        if (!TryName())
        {
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => TryName());
        }
    }

    private static FrameworkElement? FindNamed(DependencyObject root, string name)
    {
        for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Name: var n } element && n == name)
            {
                return element;
            }

            if (FindNamed(child, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private void OnToastClosed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        if (sender.DataContext is Toast toast)
        {
            Vm.RemoveToast(toast);
        }
    }

    /// <summary>
    /// About (app-info spec; installer-and-updates brief, section 3): version, license, repository link
    /// and the two update settings, saved as soon as they change.
    /// </summary>
    private async void OnAboutClick(object sender, RoutedEventArgs e)
    {
        static string T(string key) => Core.Text.Texts.Get(key);
        var caption = (Style)Application.Current.Resources["CaptionTextStyle"];
        var secondary = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
        var canChange = App.IsElevated;
        var settings = SettingsStore.Current;

        var content = new StackPanel { Spacing = 12, MaxWidth = 360 };
        content.Children.Add(new TextBlock { Text = T("About.Description"), TextWrapping = TextWrapping.Wrap });

        var facts = new StackPanel { Spacing = 2 };
        facts.Children.Add(new TextBlock { Text = string.Format(System.Globalization.CultureInfo.CurrentCulture, T("About.Version"), UpdateService.CurrentVersion.ToString(3)), Style = caption });
        facts.Children.Add(new TextBlock { Text = T("About.License"), Style = caption });
        content.Children.Add(facts);

        var linkContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        linkContent.Children.Add(new TextBlock { Text = T("About.Repository") });
        linkContent.Children.Add(new FontIcon { Glyph = "", FontSize = 12 });
        var link = new HyperlinkButton { Content = linkContent, Padding = new Thickness(0), Margin = new Thickness(0, -4, 0, 0) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, T("About.Repository"));
        link.Click += (_, _) => UpdateService.OpenInBrowser(UpdateService.RepositoryUrl);
        content.Children.Add(link);

        var updates = new StackPanel { Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
        updates.Children.Add(new TextBlock { Text = T("About.Updates"), Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] });
        if (!canChange)
        {
            var needsAdmin = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            needsAdmin.Children.Add(new FontIcon { Glyph = "", FontSize = 14, Foreground = secondary, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) });
            needsAdmin.Children.Add(new TextBlock { Text = T("About.NeedsAdmin"), TextWrapping = TextWrapping.Wrap, MaxWidth = 330, Foreground = secondary });
            updates.Children.Add(needsAdmin);
        }

        // On/Off set explicitly: the default texts come from Windows' language, the app is English-only.
        var check = new ToggleSwitch { Header = T("About.CheckForUpdates"), IsOn = settings.CheckForUpdates, IsEnabled = canChange, OnContent = T("About.On"), OffContent = T("About.Off") };
        var prereleaseHeader = new StackPanel();
        prereleaseHeader.Children.Add(new TextBlock { Text = T("About.IncludePrereleases") });
        var hint = new TextBlock { Text = T("About.IncludePrereleasesHint"), Style = caption, Foreground = secondary };
        prereleaseHeader.Children.Add(hint);
        var prerelease = new ToggleSwitch { Header = prereleaseHeader, IsOn = settings.IncludePrereleases, IsEnabled = canChange && settings.CheckForUpdates, OnContent = T("About.On"), OffContent = T("About.Off") };
        void DimHint() => hint.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[prerelease.IsEnabled ? "TextFillColorSecondaryBrush" : "TextFillColorDisabledBrush"];
        DimHint();
        prerelease.IsEnabledChanged += (_, _) => DimHint();
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(check, T("About.CheckForUpdates"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(prerelease, T("About.IncludePrereleases"));
        if (!canChange)
        {
            // Disabled switches are announced with their reason (brief section 8).
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(check, T("About.NeedsAdmin"));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(prerelease, T("About.NeedsAdmin"));
        }

        check.Toggled += (_, _) =>
        {
            SettingsStore.Save(SettingsStore.Current with { CheckForUpdates = check.IsOn });
            prerelease.IsEnabled = check.IsOn;
        };
        prerelease.Toggled += (_, _) => SettingsStore.Save(SettingsStore.Current with { IncludePrereleases = prerelease.IsOn });
        updates.Children.Add(check);
        updates.Children.Add(prerelease);
        updates.Children.Add(new TextBlock { Text = T("About.Privacy"), Style = caption, Foreground = secondary, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(updates);

        var title = new StackPanel { Spacing = 8 };
        title.Children.Add(new Image
        {
            Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri("ms-appx:///Assets/WinParted-64.png")),
            Width = 32,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
        });
        title.Children.Add(new TextBlock { Text = "WinParted" });

        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            CloseButtonText = T("Dlg.Close"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot,
        };

        // Start on Close, the highlighted button, so Enter closes the dialog like every other one
        // (app-info spec); Tab then goes link, switches, Close.
        dialog.Opened += (_, _) => (FindNamed(dialog, "CloseButton") as Control)?.Focus(FocusState.Programmatic);
        await dialog.ShowAsync();
    }

    private void OnRestartAsAdminClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // The user declined the prompt; stay on this screen.
        }
    }

    private static Button? FindFirstButton(DependencyObject root)
    {
        for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            if (child is Button b)
            {
                return b;
            }

            if (FindFirstButton(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
