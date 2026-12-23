using Dynamo.Configuration;
using Dynamo.Controls;
using Dynamo.Graph;
using Dynamo.Graph.Nodes;
using Dynamo.Graph.Notes;
using Dynamo.Graph.Presets;
using Dynamo.Graph.Workspaces;
using Dynamo.Logging;
using Dynamo.Models;
using Dynamo.Nodes;
using Dynamo.PackageManager;
using Dynamo.PackageManager.UI;
using Dynamo.PythonServices;
using Dynamo.Search.SearchElements;
using Dynamo.Selection;
using Dynamo.Services;
using Dynamo.UI.Commands;
using Dynamo.UI.Controls;
using Dynamo.UI.Prompts;
using Dynamo.Utilities;
using Dynamo.ViewModels;
using Dynamo.Views;
using Dynamo.Wpf;
using Dynamo.Wpf.Authentication;
using Dynamo.Wpf.Extensions;
using Dynamo.Wpf.UI;
using Dynamo.Wpf.UI.GuidedTour;
using Dynamo.Wpf.Utilities;
using Dynamo.Wpf.Views;
using Dynamo.Wpf.Views.Debug;
using Dynamo.Wpf.Views.FileTrust;
using Dynamo.Wpf.Views.GuidedTour;
using Dynamo.Wpf.Windows;
using HelixToolkit.Wpf.SharpDX;
using ICSharpCode.AvalonEdit;
using PythonNodeModels;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Exception = System.Exception;
using Image = System.Windows.Controls.Image;
using Point = System.Windows.Point;
using Res = Dynamo.Wpf.Properties.Resources;
using ResourceNames = Dynamo.Wpf.Interfaces.ResourceNames;
using Size = System.Windows.Size;
using String = System.String;

namespace Dynamo.Controls
{
    /// <summary>
    ///     Interaction logic for DynamoView.xaml
    /// </summary>
    public partial class DynamoView : Window, IDisposable
    {
        public const string BackgroundPreviewName = "BackgroundPreview";
        private const int SideBarCollapseThreshold = 20;
        private const int RightSideBarCollapseThreshold = 100;
        private const int navigationInterval = 100;
        private const string GraphMetadataExtensionId = "28992e1d-abb9-417f-8b1b-05e053bee670";
        internal const string AutodeskAssistantExtensionId = "d2599b24-88a6-47e6-be0c-25df5702f5a7";
        internal const string McpViewExtensionId = "FAB268A8-6C83-4389-8AB8-F9AE92D6091E";
        // This is used to determine whether ESC key is being held down
        private bool IsEscKeyPressed = false;
        private bool escClearedAIHighlight = false;
        // internal for testing.
        internal readonly NodeViewCustomizationLibrary nodeViewCustomizationLibrary;
        private double restoreWidth = 0;
        private DynamoViewModel dynamoViewModel;
        private readonly Stopwatch _timer;
        private StartPageViewModel startPage;
        private int tabSlidingWindowStart, tabSlidingWindowEnd;
        private readonly LoginService loginService;
        private ShortcutToolbar shortcutBar;
        private PreferencesView preferencesWindow;
        private PackageManagerView packageManagerWindow;
        private bool loaded = false;
        private bool graphMetadataHooked;
        private MenuItem graphPropsGeneralMenuItem;
        private MenuItem graphPropsExtensionMenuItem;
        // This is to identify whether the PerformShutdownSequenceOnViewModel() method has been
        // called on the view model and the process is not cancelled
        private bool isPSSCalledOnViewModelNoCancel = false;
        private readonly DispatcherTimer _workspaceResizeTimer = new DispatcherTimer { Interval = new TimeSpan(0, 0, 0, 0, 500), IsEnabled = false };
        private ViewLoadedParams sharedViewExtensionLoadedParams;
        /// <summary>
        /// keeps the width right menu of the ShourtcutBar
        /// </summary>
        private double toolBarRightMenuWidth = 0;
        /// <summary>
        /// Keeps the additional Width based on the paddings and margins from the shorcutBar controls to calculate the whole Width
        /// </summary>
        private double additionalWidth = 50;

        /// <summary>
        /// Extensions currently displayed as windows.
        /// Made internal for testing purposes only.
        /// </summary>
        internal Dictionary<string, ExtensionWindow> ExtensionWindows { get; set; } = new Dictionary<string, ExtensionWindow>();
        internal ViewExtensionManager viewExtensionManager;
        internal Watch3DView BackgroundPreview { get; private set; }

        private FileTrustWarning fileTrustWarningPopup = null;

        internal ShortcutToolbar ShortcutBar { get { return shortcutBar; } }

        internal PreferencesView PreferencesWindow
        {
            get { return preferencesWindow; }
        }

        internal Dynamo.UI.Views.HomePage homePage;

        /// <summary>
        /// Keeps the default value of the Window's MinWidth to calculate it again later
        /// </summary>
        internal double DefaultMinWidth = 0;

        /// <summary>
        /// Command to toggle the library (left) sidebar visibility.
        /// </summary>
        public ICommand ToggleLibrarySidebarCommand { get; private set; }

        /// <summary>
        /// Command to toggle the extensions (right) sidebar visibility.
        /// </summary>
        public ICommand ToggleExtensionsSidebarCommand { get; private set; }

        /// <summary>
        /// Constructor
        /// </summary>
        /// <param name="dynamoViewModel">Dynamo view model</param>
        public DynamoView(DynamoViewModel dynamoViewModel)
        {
            // The user's choice to enable hardware acceleration is now saved in
            // the Dynamo preferences. It is set to true by default. 
            // When the view is constructed, we enable or disable hardware acceleration based on that preference. 
            // This preference is not exposed in the UI and can be used to debug hardware issues only
            // by modifying the preferences xml.
            RenderOptions.ProcessRenderMode = dynamoViewModel.Model.PreferenceSettings.UseHardwareAcceleration ?
                RenderMode.Default : RenderMode.SoftwareOnly;

            this.dynamoViewModel = dynamoViewModel;
            this.dynamoViewModel.UIDispatcher = Dispatcher;
            nodeViewCustomizationLibrary = new NodeViewCustomizationLibrary(this.dynamoViewModel.Model.Logger);

            DataContext = dynamoViewModel;
            Title = dynamoViewModel.BrandingResourceProvider.GetString(ResourceNames.MainWindow.Title);

            tabSlidingWindowStart = tabSlidingWindowEnd = 0;

            //Initialize the ViewExtensionManager with the CommonDataDirectory so that view extensions found here are checked first for dll's with signed certificates
            viewExtensionManager = new ViewExtensionManager(dynamoViewModel.Model.ExtensionManager);

            _timer = new Stopwatch();
            _timer.Start();

            ToggleLibrarySidebarCommand = new DelegateCommand(_ => ToggleLibrarySidebarCollapseStatus());
            ToggleExtensionsSidebarCommand = new DelegateCommand(_ => ToggleExtensionBarCollapseStatus());

            InitializeComponent();

            Loaded += DynamoView_Loaded;
            Unloaded += DynamoView_Unloaded;

            SizeChanged += DynamoView_SizeChanged;
            LocationChanged += DynamoView_LocationChanged;
            MouseLeftButtonDown += DynamoView_MouseLeftButtonDown;

            // Apply appropriate expand/collapse library button state depending on initial width
            UpdateLibraryCollapseIcon();

            // Restore the saved window bounds, but only when they still land on a
            // currently-connected display. When the monitor Dynamo was last shown
            // on is no longer available (undocking, disconnected displays, remote
            // sessions, changed multi-monitor layouts), the saved position can
            // place the window entirely off-screen with no reliable way to recover
            // it. In that case, recenter on the primary monitor's working area.
            var savedBounds = new Rect(
                dynamoViewModel.Model.PreferenceSettings.WindowX,
                dynamoViewModel.Model.PreferenceSettings.WindowY,
                Math.Max(0, dynamoViewModel.Model.PreferenceSettings.WindowW),
                Math.Max(0, dynamoViewModel.Model.PreferenceSettings.WindowH));

            // SystemParameters.WorkArea is already in device-independent units,
            // so it can be used as the fallback without conversion.
            var restoredBounds = GetRestoredWindowBounds(
                savedBounds, GetScreenWorkAreas(), SystemParameters.WorkArea);
            Left = restoredBounds.Left;
            Top = restoredBounds.Top;
            Width = restoredBounds.Width;
            Height = restoredBounds.Height;

            _workspaceResizeTimer.Tick += _resizeTimer_Tick;

            if (dynamoViewModel.Model.AuthenticationManager.HasAuthProvider)
            {
                loginService = new LoginService(this, new System.Windows.Forms.WindowsFormsSynchronizationContext());
                dynamoViewModel.Model.AuthenticationManager.AuthProvider.RequestLogin += loginService.ShowLogin;
            }

            DynamoModel.OnRequestUpdateLoadBarStatus(new SplashScreenLoadEventArgs(Res.SplashScreenViewExtensions, 100));
            var viewExtensions = new List<IViewExtension>();
            foreach (var dir in dynamoViewModel.Model.PathManager.ViewExtensionsDirectories)
            {
                viewExtensions.AddRange(viewExtensionManager.ExtensionLoader.LoadDirectory(dir));
            }

            viewExtensionManager.MessageLogged += Log;

            var startupParams = new ViewStartupParams(dynamoViewModel);

            foreach (var ext in viewExtensions)
            {
                try
                {
                    if (DisableExtensionWhenNoNetworkMode(ext.UniqueId, ext.Name, "added"))
                    {
                        continue;
                    }

                    if (ext is ILogSource logSource)
                    {
                        logSource.MessageLogged += Log;
                    }

                    if (ext is INotificationSource notificationSource)
                    {
                        notificationSource.NotificationLogged += LogNotification;
                    }

                    ext.Startup(startupParams);
                    // if we are starting ViewExtension (A) which is a source of other extensions (like packageManager)
                    // then we can start the ViewExtension(s) (B) that it requested be loaded.
                    if (ext is IViewExtensionSource)
                    {
                        foreach (var loadedExtension in ((ext as IViewExtensionSource).RequestedExtensions))
                        {
                            (loadedExtension).Startup(startupParams);
                        }
                    }
                    viewExtensionManager.Add(ext);

                }
                catch (Exception exc)
                {
                    Log(ext.Name + ": " + exc.Message);
                }
            }

            // when an extension is added if dynamoView is loaded, call loaded on
            // that extension (this alerts late loaded extensions).
            this.viewExtensionManager.ExtensionAdded += (extension) =>
             {
                 if (this.loaded)
                 {
                     DynamoLoadedViewExtensionHandler(new ViewLoadedParams(this, this.dynamoViewModel),
                         new List<IViewExtension>() { extension });
                 }
             };

            // Add an event handler to check if the collection is modified.   
            dynamoViewModel.SideBarTabItems.CollectionChanged += this.OnCollectionChanged;

            this.HideOrShowRightSideBar();

            this.dynamoViewModel.RequestPaste += OnRequestPaste;
            this.dynamoViewModel.RequestCloseHomeWorkSpace += OnRequestCloseHomeWorkSpace;
            this.dynamoViewModel.RequestReturnFocusToView += OnRequestReturnFocusToView;
            this.dynamoViewModel.Model.WorkspaceSaving += OnWorkspaceSaving;
            this.dynamoViewModel.Model.WorkspaceOpened += OnWorkspaceOpened;
            this.dynamoViewModel.Model.WorkspaceAdded += OnWorkspaceAdded;
            this.dynamoViewModel.Model.WorkspaceHidden += OnWorkspaceHidden;
            this.dynamoViewModel.RequestEnableShortcutBarItems += DynamoViewModel_RequestEnableShortcutBarItems;
            this.dynamoViewModel.RequestExportWorkSpaceAsImage += OnRequestExportWorkSpaceAsImage;
            this.dynamoViewModel.ShowGraphPropertiesRequested += DynamoViewModel_ShowGraphPropertiesRequested;

            //add option to update python engine for all python nodes in the workspace.
            AddPythonEngineToMainMenu();
            PythonEngineManager.Instance.AvailableEngines.CollectionChanged += OnPythonEngineListUpdated;
            dynamoViewModel.Owner = this;

            FocusableGrid.InputBindings.Clear();

            if (fileTrustWarningPopup == null)
            {
                fileTrustWarningPopup = new FileTrustWarning(this);
            }
            if (!DynamoModel.IsTestMode && string.IsNullOrEmpty(DynamoModel.HostAnalyticsInfo.HostName) && Application.Current != null)
            {
                Application.Current.MainWindow = this;
            }

            DefaultMinWidth = MinWidth;
            PinHomeButton();
        }

        private void DynamoViewModel_ShowGraphPropertiesRequested(object sender, EventArgs e)
        {
            EnsureGraphPropertiesBinding();

            var provider = viewExtensionManager.ViewExtensions
                .OfType<IExtensionMenuProvider>()
                .FirstOrDefault(ext => (ext as IViewExtension)?.UniqueId == GraphMetadataExtensionId);

            var extItem = provider?.GetFileMenuItem();
            if (extItem == null) return;

            extItem.IsChecked = !extItem.IsChecked;
        }

        private void EnsureGraphPropertiesBinding()
        {
            if (graphMetadataHooked) return;

            graphPropsGeneralMenuItem = this.FindName("general") as MenuItem;
            if (graphPropsGeneralMenuItem == null) return;

            var provider = viewExtensionManager.ViewExtensions
                .OfType<IExtensionMenuProvider>()
                .FirstOrDefault(ext => (ext as IViewExtension)?.UniqueId == GraphMetadataExtensionId);

            graphPropsExtensionMenuItem = provider?.GetFileMenuItem();
            if (graphPropsExtensionMenuItem == null) return;

            graphPropsGeneralMenuItem.IsCheckable = true;
            graphPropsGeneralMenuItem.IsChecked = graphPropsExtensionMenuItem.IsChecked;

            graphPropsExtensionMenuItem.Checked += OnGraphMetadataChecked;
            graphPropsExtensionMenuItem.Unchecked += OnGraphMetadataUnchecked;

            graphMetadataHooked = true;
        }

        private void OnGraphMetadataChecked(object sender, RoutedEventArgs e)
        {
            if (graphPropsGeneralMenuItem != null)
            {
                graphPropsGeneralMenuItem.IsChecked = true;
            }
        }

        private void OnGraphMetadataUnchecked(object sender, RoutedEventArgs e)
        {
            if (graphPropsGeneralMenuItem != null)
            {
                graphPropsGeneralMenuItem.IsChecked = false;
            }
        }

        private void OnRequestCloseHomeWorkSpace()
        {
            CalculateWindowMinWidth();
        }

        private void OnPythonEngineListUpdated(object sender, NotifyCollectionChangedEventArgs e)
        {
            //Update the main menu Python Engine list whenever a python engine is added or removed.
            AddPythonEngineToMainMenu();
        }

        /// <summary>
        /// Populates the PythonEngineMenu in the main menu bar with currently available python engines.
        /// </summary>
        private void AddPythonEngineToMainMenu()
        {
            PythonEngineMenu.Items.Clear();
            var availablePythonEngines = PythonEngineManager.Instance.AvailableEngines.Select(x => x.Name).ToList();
            availablePythonEngines.Select(pythonEngine => new MenuItem
            {
                Header = pythonEngine,
                Command = dynamoViewModel.UpdateAllPythonEngineCommand,
                CommandParameter = pythonEngine
            }).ToList().ForEach(x => PythonEngineMenu.Items.Add(x));
        }

        private void OnWorkspaceHidden(WorkspaceModel workspace)
        {
            CalculateWindowMinWidth();
        }

        private void OnWorkspaceAdded(WorkspaceModel workspace)
        {
            CalculateWindowMinWidth();
        }

        private void OnRequestExportWorkSpaceAsImage(object parameter)
        {
            var workspace = this.ChildOfType<WorkspaceView>();
            WorkspaceView.ExportImageResult isCurrentWorkSpaceValidForImage = workspace.ValidateWorkspaceForExport();

            if (isCurrentWorkSpaceValidForImage == WorkspaceView.ExportImageResult.IsValidAsImage)
            {
                dynamoViewModel.ShowSaveImageDialogAndSave(parameter);
            }
            else if (isCurrentWorkSpaceValidForImage == WorkspaceView.ExportImageResult.EmptyDrawing)
            {
                dynamoViewModel.ToastManager?.CreateRealTimeInfoWindow(Res.CantExportWorkspaceAsImageEmptyMessage, true);
            }
            else if (isCurrentWorkSpaceValidForImage == WorkspaceView.ExportImageResult.NotValidAsImage)
            {
                dynamoViewModel.ToastManager?.CreateRealTimeInfoWindow(Res.CantExportWorkspaceAsImageNotValidMessage, true);
            }
        }

        void DynamoView_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (PreferencesWindow != null && PreferencesWindow.IsLoaded)
            {
                dynamoViewModel.ToastManager?.CreateRealTimeInfoWindow(Res.PreferencesMustBeClosedMessage, true);
            }
        }

        private void DynamoViewModel_RequestEnableShortcutBarItems(bool enable)
        {
            if (!(exportMenu is null))
            {
                exportMenu.IsEnabled = enable;
            }

            if (!(shortcutBar is null))
            {
                shortcutBar.IsNewButtonEnabled = enable;
                shortcutBar.IsOpenButtonEnabled = enable;
                shortcutBar.IsLoginMenuEnabled = enable;
                shortcutBar.IsExportMenuEnabled = enable;
                shortcutBar.IsNotificationCenterEnabled = enable;

                if (dynamoViewModel.ShowStartPage)
                {
                    shortcutBar.IsNewButtonEnabled = true;
                    shortcutBar.IsOpenButtonEnabled = true;
                    shortcutBar.IsLoginMenuEnabled = true;
                    shortcutBar.IsNotificationCenterEnabled = true;
                }

                if (dynamoViewModel.Model.NoNetworkMode)
                {
                    shortcutBar.IsLoginMenuEnabled = false;
                }
            }
        }

        private void OnWorkspaceOpened(WorkspaceModel workspace)
        {
            if (!(exportMenu is null))
            {
                exportMenu.IsEnabled = true;
            }
            if (!(shortcutBar is null))
            {
                shortcutBar.IsExportMenuEnabled = true;
            }

            if (!(workspace is HomeWorkspaceModel hws))
                return;

            foreach (var extension in viewExtensionManager.StorageAccessViewExtensions)
            {
                DynamoModel.RaiseIExtensionStorageAccessWorkspaceOpened(hws, extension, dynamoViewModel.Model.Logger);
            }
        }

        private void OnWorkspaceSaving(WorkspaceModel workspace, Graph.SaveContext saveContext)
        {
            if (!(workspace is HomeWorkspaceModel hws))
                return;

            foreach (var extension in viewExtensionManager.StorageAccessViewExtensions)
            {
                DynamoModel.RaiseIExtensionStorageAccessWorkspaceSaving(hws, extension, saveContext, dynamoViewModel.Model.Logger);
            }

            dynamoViewModel?.CheckOnlineAccess();
        }

        private void OnPythonEngineUpgradeToastRequested(string msg, bool stayOpen, string filePath)
        {
            Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.ContextIdle,
                new Action(() =>
                {
                    Uri fileUri = null;
                    var hasFile = !string.IsNullOrWhiteSpace(filePath) && Uri.TryCreate(filePath, UriKind.Absolute, out fileUri);

                    dynamoViewModel.ToastManager?.CreateRealTimeInfoWindow(
                        msg,
                        stayOpen,
                        headerText: Res.CPython3EngineNotificationMessageBoxHeader,
                        hyperlinkText: Res.LearnMore,
                        hyperlinkUri: new Uri(Res.CPython3EngineUpgradeLearnMoreUri),
                        fileLinkUri: hasFile ? fileUri : null);
                }));
        }

        /// <summary>
        /// Result of <see cref="AddOrFocusExtensionControl"/>, distinguishing a genuinely blocked
        /// extension (NoNetworkMode/IDSDK) from one that was simply already open.
        /// </summary>
        internal enum ExtensionControlResult
        {
            Added,
            AlreadyPresent,
            Blocked
        }

        /// <summary>
        /// Adds an extension control or if it already exists it makes sure it is focused.
        /// The control may be added as a window or a tab in the extension bar depending on settings.
        /// </summary>
        /// <param name="viewExtension">View extension adding the content</param>
        /// <param name="content">Control being added</param>
        internal ExtensionControlResult AddOrFocusExtensionControl(IViewExtension viewExtension, UIElement content)
        {
            // Order matters. DisableExtensionWhenIDSDKNotInitialized reads
            // IDSDKManager.IsIDSDKInitialized, whose getter calls Initialize() as a side effect —
            // and that is what maps AdskIdentitySDK.dll into the process. The MCP probe can only
            // return a definitive answer once the module is mapped, so it must run after it;
            // otherwise it reports Unknown and fails open. Same reasoning as the comment in
            // DynamoLoadedViewExtensionHandler.
            if (DisableExtensionWhenNoNetworkMode(viewExtension.UniqueId, viewExtension.Name, "opened") ||
                DisableExtensionWhenIDSDKNotInitialized(viewExtension.UniqueId, viewExtension.Name, "opened") ||
                DisableExtensionWhenMcpTokenValidationUnavailable(viewExtension.UniqueId, viewExtension.Name))
                return ExtensionControlResult.Blocked;

            var window = ExtensionWindows.ContainsKey(viewExtension.Name) ? ExtensionWindows[viewExtension.Name] : null;
            var tab = FindExtensionTab(viewExtension);
            var addExtensionControl = window == null && tab == null;

            if (addExtensionControl)
            {
                CreateExtensionControl(viewExtension, content);
            }
            else
            {
                FocusExtensionControl(window, tab);
            }

            return addExtensionControl ? ExtensionControlResult.Added : ExtensionControlResult.AlreadyPresent;
        }

        /// <summary>
        /// Creates a new extension control (as a floating window or a tab, per its settings)
        /// for a view extension that isn't currently open.
        /// </summary>
        private void CreateExtensionControl(IViewExtension viewExtension, UIElement content)
        {
            var settings = this.dynamoViewModel.PreferenceSettings.ViewExtensionSettings.Find(s => s.UniqueId == viewExtension.UniqueId);
            // Create default settings if they do not currently exist
            if (settings == null)
            {
                settings = new ViewExtensionSettings()
                {
                    Name = viewExtension.Name,
                    UniqueId = viewExtension.UniqueId,
                    DisplayMode = ViewExtensionDisplayMode.DockRight
                };
                this.dynamoViewModel.PreferenceSettings.ViewExtensionSettings.Add(settings);
            }

            if (this.dynamoViewModel.PreferenceSettings.EnablePersistExtensions)
            {
                settings.IsOpen = true;
            }

            if (settings.DisplayMode == ViewExtensionDisplayMode.FloatingWindow)
            {
                AddExtensionWindow(viewExtension, content, settings.WindowSettings);
            }
            else
            {
                AddExtensionTab(viewExtension, content);
            }
        }

        /// <summary>
        /// Sets focus on an already-open extension control, whether it's a floating window
        /// or a tab (making sure the extension bar is visible first, for the tab case).
        /// </summary>
        private void FocusExtensionControl(ExtensionWindow window, TabItem tab)
        {
            if (window != null)
            {
                window.Focus();
            }
            else if (tab != null)
            {
                // Make sure the extension bar is visible
                if (ExtensionsCollapsed)
                {
                    ToggleExtensionBarCollapseStatus();
                }

                tabDynamic.SelectedItem = tab;
            }
        }

        private void AddExtensionWindow(IViewExtension viewExtension, UIElement content, WindowSettings windowSettings)
        {
            ExtensionWindow window;
            if (windowSettings == null)
            {
                window = new ExtensionWindow();
                window.Owner = this;
            }
            else
            {
                var windowRect = new ModelessChildWindow.WindowRect()
                {
                    Left = windowSettings.Left,
                    Top = windowSettings.Top,
                    Width = windowSettings.Width,
                    Height = windowSettings.Height
                };
                window = new ExtensionWindow(this, ref windowRect);
                if (windowSettings.Status == WindowStatus.Maximized)
                {
                    // Rather than setting the WindowState here, this is delayed to the Loaded event.
                    // This helps overcome a bug which makes the window appear always on the primary screen.
                    window.ShouldMaximize = true;
                }
            }

            // Setting the content of the undocked window
            // Icon is passed from DynamoView (respecting Host integrator icon)
            SetApplicationIcon();
            window.Icon = this.Icon;
            if (content is Window container)
            {
                content = container.Content as UIElement;
                container.Owner = this;
            }
            window.ExtensionContent.Content = content;
            window.Title = viewExtension.Name;
            window.Tag = viewExtension;
            window.Uid = viewExtension.UniqueId;
            window.Closing += ExtensionWindow_Closing;
            window.Closed += ExtensionWindow_Closed;

            window.Show();

            ExtensionWindows.Add(viewExtension.Name, window);
        }

        private void ExtensionWindow_Closing(object sender, CancelEventArgs e)
        {
            var window = sender as ExtensionWindow;
            SaveExtensionWindowSettings(window);
        }

        private void SaveExtensionWindowSettings(ExtensionWindow window)
        {
            var extension = window.Tag as IViewExtension;
            var settings = this.dynamoViewModel.Model.PreferenceSettings.ViewExtensionSettings.Find(ext => ext.UniqueId == extension.UniqueId);
            if (settings != null)
            {
                if (settings.WindowSettings == null)
                {
                    settings.WindowSettings = new WindowSettings();
                }
                settings.WindowSettings.Status = window.WindowState == WindowState.Maximized ? WindowStatus.Maximized : WindowStatus.Normal;
                settings.WindowSettings.Left = (int)window.SavedWindowRect.Left;
                settings.WindowSettings.Top = (int)window.SavedWindowRect.Top;
                settings.WindowSettings.Width = (int)window.SavedWindowRect.Width;
                settings.WindowSettings.Height = (int)window.SavedWindowRect.Height;
            }
        }

        private void AddExtensionTab(IViewExtension viewExtension, UIElement content)
        {
            // creates a new tab item
            var tab = new TabItem();
            tab.Header = viewExtension.Name;
            tab.Tag = viewExtension;
            tab.Uid = viewExtension.UniqueId;
            tab.HeaderTemplate = tabDynamic.FindResource("TabHeader") as DataTemplate;

            // setting the extension UI to the current tab content 
            // based on whether it is a UserControl element or window element. 
            if (content is Window container)
            {
                content = container.Content as UIElement;
                // Make sure the extension window closes with Dynamo
                container.Owner = this;
            }
            tab.Content = content;

            //Insert the tab at the end
            dynamoViewModel.SideBarTabItems.Insert(dynamoViewModel.SideBarTabItems.Count, tab);

            tabDynamic.SelectedItem = tab;
        }
        private void UpdateNodeIcons_Click(object sender, RoutedEventArgs e)
        {
            var updateNodeIconsWindow = new UpdateNodeIconsWindow(dynamoViewModel.Model.SearchModel.Entries);
            updateNodeIconsWindow.Owner = this;
            updateNodeIconsWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            updateNodeIconsWindow.ShowDialog();
        }
        /// <summary>
        /// Dock the window to right side bar panel.
        /// </summary>
        /// <param name="window">The window that needs to be docked</param>
        /// <param name="nodeModel">NodeModel, if it is a node window</param>
        /// <param name="hideUIElement">Any UI element to hide after docking it in the right sidebar(like the toolbar).</param>
        /// <returns></returns>
        internal TabItem DockWindowInSideBar(Window window, NodeModel nodeModel = null, UIElement hideUIElement = null)
        {
            var tabItem = dynamoViewModel.SideBarTabItems.OfType<TabItem>().SingleOrDefault(tabtem => tabtem.Uid.ToString() == window.Uid);
            if (tabItem != null)
            {
                tabDynamic.SelectedItem = tabItem;
                if (ExtensionsCollapsed) ToggleExtensionBarCollapseStatus();
                return tabItem;
            }

            if (hideUIElement != null)
            {
                hideUIElement.Visibility = Visibility.Collapsed;
            }

            var content = window.Content;

            // creates a new tab item
            var tab = new TabItem();
            tab.Header = window.Title;
            tab.Tag = window;
            tab.Uid = window.Uid;
            tab.HeaderTemplate = tabDynamic.FindResource("TabHeader") as DataTemplate;

            // setting the window UI to the current tab content 
            // based on whether it is a UserControl element or window element. 
            if (content is Window container)
            {
                content = container.Content as UIElement;
                // Make sure the window closes with Dynamo
                container.Owner = this;
            }
            tab.Content = content;

            //Insert the tab at the end
            dynamoViewModel.SideBarTabItems.Insert(dynamoViewModel.SideBarTabItems.Count, tab);

            tabDynamic.SelectedItem = tab;

            if (nodeModel != null)
            {
                dynamoViewModel.DockedNodeWindows.Add(window.Uid);
                dynamoViewModel.NodeWindowsState[window.Uid] = ViewExtensionDisplayMode.DockRight;
            }

            return tab;
        }

        /// <summary>
        /// This method will close an extension control, whether it's on the side bar or undocked as a window.
        /// </summary>
        /// <param name="viewExtension">Extension to be closed</param>
        /// <returns></returns>
        internal void CloseExtensionControl(IViewExtension viewExtension)
        {
            string tabName = viewExtension.Name;
            TabItem tabitem = dynamoViewModel.SideBarTabItems.OfType<TabItem>().SingleOrDefault(n => n.Header.ToString() == tabName);

            if (viewExtension is ViewExtensionBase viewExtensionBase)
            {
                viewExtensionBase.Closed();
            }

            CloseRightSideBarTab(tabitem);
            CloseExtensionWindow(tabName);
        }

        /// <summary>
        /// Event handler for the CloseButton.
        /// This method triggers the close operation on the selected tab.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        internal void OnCloseRightSideBarTab(object sender, RoutedEventArgs e)
        {
            try
            {
                string tabId = (sender as Button).Uid.ToString();
                TabItem tabitem = dynamoViewModel.SideBarTabItems.OfType<TabItem>().SingleOrDefault(n => n.Uid.ToString() == tabId);

                if (tabitem.Tag is ViewExtensionBase viewExtensionBase)
                {
                    viewExtensionBase.Closed();
                }

                NodeModel nodeModel = dynamoViewModel.GetDockedWindowNodeModel(tabitem.Uid);

                if (nodeModel is PythonNode pythonNode)
                {
                    var editor = (tabitem.Content as Grid).ChildOfType<TextEditor>();

                    if (editor != null && editor.IsModified)
                    {
                        pythonNode.OnWarnUserScript();
                        return;
                    }
                }

                CloseRightSideBarTab(tabitem);

                if (dynamoViewModel.DockedNodeWindows.Contains(tabitem.Uid))
                {
                    dynamoViewModel.DockedNodeWindows.Remove(tabitem.Uid);
                }
            }
            catch (Exception ex)
            {
                dynamoViewModel.Model.Logger.Log("Failed to close the tab from right side-bar panel.");
                dynamoViewModel.Model.Logger.Log(ex.Message);
                dynamoViewModel.Model.Logger.Log(ex.StackTrace);
            }
        }

        /// <summary>
        /// Close right side-bar panel tab by extension tab item
        /// </summary>
        /// <param name="tabitem">target tab item</param>
        internal void CloseRightSideBarTab(TabItem tabitem)
        {
            TabItem tabToBeRemoved = tabitem;

            // get the selected tab
            TabItem selectedTab = tabDynamic.SelectedItem as TabItem;

            if (tabToBeRemoved != null && dynamoViewModel.SideBarTabItems.Count > 0)
            {
                // Remove the tab from the binding collection SideBarTabItems 
                dynamoViewModel.SideBarTabItems.Remove(tabToBeRemoved);
                // Disconnect content from tab to allow it to be moved.
                tabToBeRemoved.Content = null;

                // Highlight previously selected tab. if that is removed then Highlight the first tab
                if (selectedTab.Equals(tabToBeRemoved))
                {
                    if (dynamoViewModel.SideBarTabItems.Count > 0)
                    {
                        selectedTab = dynamoViewModel.SideBarTabItems[0];
                    }
                }
                tabDynamic.SelectedItem = selectedTab;
            }
        }

        private void CloseExtensionWindow(string name)
        {
            if (ExtensionWindows.ContainsKey(name))
            {
                var extension = ExtensionWindows[name];
                extension.Close();
                // Disconnect content to allow it to be moved.
                extension.ExtensionContent.Content = null;
                ExtensionWindows.Remove(name);
            }
        }

        internal void OnUndockRightSideBarTab(object sender, RoutedEventArgs e)
        {
            try
            {
                var tabId = (sender as Button).Uid.ToString();
                var tabItem = dynamoViewModel.SideBarTabItems.OfType<TabItem>().SingleOrDefault(tab => tab.Uid.ToString() == tabId);
                var tabName = tabItem.Header.ToString();

                // If docked window is a node window, undock the window and call the action on the node. 
                if (dynamoViewModel.DockedNodeWindows.Contains(tabItem.Uid))
                {
                    UndockWindow(tabItem);
                }
                else// if it an extension, undock the extension and update settings.
                {
                    UndockExtension(tabItem);
                    Analytics.TrackEvent(
                                   Actions.Undock,
                                   Categories.ViewExtensionOperations, tabName);
                }
            }
            catch (Exception ex)
            {
                dynamoViewModel.Model.Logger.Log("Failed to undock the tab from right side-bar panel.");
                dynamoViewModel.Model.Logger.Log(ex.Message);
                dynamoViewModel.Model.Logger.Log(ex.StackTrace);
            }
        }

        /// <summary>
        /// Undocks the extension with the given name.
        /// Made internal for testing purposes only.
        /// </summary>
        /// <param name="name">Name of the extension</param>
        internal void UndockExtension(string name)
        {
            var tabItem = dynamoViewModel.SideBarTabItems.OfType<TabItem>().SingleOrDefault(tab => tab.Header.ToString() == name);
            var content = tabItem.Content as UIElement;
            CloseRightSideBarTab(tabItem);
            var extension = tabItem.Tag as IViewExtension;
            var settings = this.dynamoViewModel.PreferenceSettings.ViewExtensionSettings.Find(s => s.UniqueId == extension.UniqueId);
            AddExtensionWindow(extension, content, settings?.WindowSettings);
            if (settings != null)
            {
                settings.DisplayMode = ViewExtensionDisplayMode.FloatingWindow;
            }
        }

        /// <summary>
        /// Undocks the extension from the right side bar.
        /// </summary>
        /// <param name="tabItem">Tab item to be undocked</param>
        internal void UndockExtension(TabItem tabItem)
        {
            var content = tabItem.Content as UIElement;
            CloseRightSideBarTab(tabItem);
            var extension = tabItem.Tag as IViewExtension;
            var settings = this.dynamoViewModel.PreferenceSettings.ViewExtensionSettings.Find(s => s.UniqueId == extension.UniqueId);
            AddExtensionWindow(extension, content, settings?.WindowSettings);
            if (settings != null)
            {
                settings.DisplayMode = ViewExtensionDisplayMode.FloatingWindow;
            }
        }

        /// <summary>
        /// Undocks to an internal Dynamo window by checking the window type.
        /// </summary>
        /// <param name="tabItem">Tab item to be undocked</param>
        internal void UndockWindow(TabItem tabItem)
        {
            NodeModel nodeModel = dynamoViewModel.GetDockedWindowNodeModel(tabItem.Uid);

            dynamoViewModel.NodeWindowsState[tabItem.Uid] = ViewExtensionDisplayMode.FloatingWindow;

            //if the undocked window is a python node, open the script edit window.
            if (nodeModel is PythonNode)
            {
                var pythonNode = nodeModel as PythonNode;
                Window window = tabItem.Tag as Window;
                var textEditor = window.FindName("editText") as TextEditor;

                if (textEditor.IsModified)
                {
                    pythonNode.OnNodeEdited(textEditor.Text);
                }
                else
                {
                    pythonNode.OnNodeEdited(null);
                }

                Analytics.TrackEvent(
                               Actions.Undock,
                               Categories.PythonOperations, tabItem.Header.ToString());
            }

            CloseRightSideBarTab(tabItem);
            dynamoViewModel.DockedNodeWindows.Remove(tabItem.Uid);
        }

        /// <summary>
        /// Sets DynamoView icon to that of the currently running application. This is set for reuse
        /// in custom child windows rather than for the main window itself, which is not customized.
        /// </summary>
        private void SetApplicationIcon()
        {
            if (this.Icon == null && !DynamoModel.IsTestMode)
            {
                var applicationPath = Process.GetCurrentProcess().MainModule.FileName;
                try
                {
                    var icon = System.Drawing.Icon.ExtractAssociatedIcon(applicationPath);
                    var bmp = icon.ToBitmap();
                    MemoryStream stream = new MemoryStream();
                    bmp.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                    stream.Seek(0, SeekOrigin.Begin);
                    PngBitmapDecoder pngDecoder = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.Default);
                    this.Icon = pngDecoder.Frames[0];
                }
                catch (Exception ex)
                {
                    Log(string.Format(Dynamo.Wpf.Properties.Resources.ErrorLoadingIcon, ex.Message));
                }
            }
        }

        private void ExtensionWindow_Closed(object sender, EventArgs e)
        {
            var window = sender as ExtensionWindow;
            var extName = window.Title;
            var content = window.ExtensionContent.Content as UIElement;
            // Release content from window
            window.ExtensionContent.Content = null;
            ExtensionWindows.Remove(extName);
            var extension = window.Tag as IViewExtension;
            if (window.DockRequested)
            {
                AddExtensionTab(extension, content);

                var settings = this.dynamoViewModel.PreferenceSettings.ViewExtensionSettings.Find(s => s.UniqueId == extension.UniqueId);
                if (settings != null)
                {
                    settings.DisplayMode = ViewExtensionDisplayMode.DockRight;
                }
                Analytics.TrackEvent(Actions.Dock, Categories.ViewExtensionOperations, extName);
            }
            else
            {
                if (extension is ViewExtensionBase viewExtensionBase)
                {
                    viewExtensionBase.Closed();
                }
            }
        }

        // This event is triggered when the tabitems list is changed and will show/hide the right side bar accordingly.
        private void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            this.HideOrShowRightSideBar(e.Action);
        }

        private TabItem FindExtensionTab(IViewExtension viewExtension)
        {
            foreach (var tabItem in dynamoViewModel.SideBarTabItems)
            {
                if (tabItem.Tag is IViewExtension extension && extension.GetType().Equals(viewExtension.GetType()))
                {
                    return tabItem;
                }
            }
            return null;
        }

        private void OnRequestReturnFocusToView()
        {
            // focusing grid allows to remove focus from current textbox
            FocusableGrid.Focus();
            // keep handling input bindings of DynamoView
            Keyboard.Focus(this);
        }

        /// <summary>
        /// Tab on the window selects neighbouring nodes, so a plain Tab moves to a sparkle
        /// instead, unless focus is in a menu, toolbar, or editor. Narrator speaks when the
        /// sparkle gets focus. The next Tab moves to the next sparkle, and from the last one
        /// it moves on, so focus can leave. Ctrl+Tab and Alt+Tab are not taken.
        /// </summary>
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Handled || e.Key != Key.Tab || Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None)
            {
                return;
            }

            var focused = Keyboard.FocusedElement as DependencyObject;
            if (focused == null || IsTyping(focused) || IsInChangedInput(focused) || KeepsItsOwnTab(focused))
            {
                return;
            }

            var current = BadgeWithFocus(focused);
            if (current != null)
            {
                var next = NextVisibleBadge(current);
                if (next != null)
                {
                    Keyboard.Focus(next);
                }
                else
                {
                    // Leave the sparkle for the next control. Handling the key stops Tab from
                    // selecting neighbouring nodes instead.
                    current.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                }

                e.Handled = true;
                return;
            }

            var badge = BadgeToEnter();
            if (badge == null)
            {
                return;
            }

            Keyboard.Focus(badge);
            e.Handled = true;
        }

        private static bool IsTyping(DependencyObject element)
        {
            for (var current = element; current != null; current = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current))
            {
                if (current is TextBoxBase or PasswordBox)
                {
                    return true;
                }

                // Code block and Python editors
                if (current.GetType().Name == "TextArea")
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The sparkle that has focus, or null.</summary>
        private static Button BadgeWithFocus(DependencyObject element)
        {
            for (var current = element; current != null; current = ParentOf(current))
            {
                if (current is Button button && button.Name == "aiBadge")
                {
                    return button;
                }
            }

            return null;
        }

        /// <summary>A changed input handles Tab itself, to open its review panel.</summary>
        private static bool IsInChangedInput(DependencyObject element)
        {
            for (var current = element; current != null; current = ParentOf(current))
            {
                if (current is InPorts)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Menus, toolbars, lists, and tab controls keep Tab. The canvas and the window itself do not.
        /// </summary>
        private static bool KeepsItsOwnTab(DependencyObject element)
        {
            for (var current = element; current != null; current = ParentOf(current))
            {
                if (current is WorkspaceView)
                {
                    return false;
                }

                if (current is MenuBase or ToolBar or ComboBox or TabControl or ListBox or TreeView)
                {
                    return true;
                }
            }

            return false;
        }

        private static DependencyObject ParentOf(DependencyObject element)
        {
            return VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element);
        }

        /// <summary>The next sparkle after this one, or null when this is the last.</summary>
        private Button NextVisibleBadge(Button current)
        {
            var passed = false;
            foreach (var node in this.ChildrenOfType<NodeView>())
            {
                if (node.AIBadge is not Button badge || !badge.IsVisible)
                {
                    continue;
                }

                if (passed)
                {
                    return badge;
                }

                if (ReferenceEquals(badge, current))
                {
                    passed = true;
                }
            }

            return null;
        }

        /// <summary>The selected node's sparkle, or the first visible one.</summary>
        private Button BadgeToEnter()
        {
            Button first = null;
            foreach (var node in this.ChildrenOfType<NodeView>())
            {
                if (node.AIBadge is not Button badge || !badge.IsVisible)
                {
                    continue;
                }

                if (first == null)
                {
                    first = badge;
                }

                if (node.ViewModel?.IsSelected == true)
                {
                    return badge;
                }
            }

            return first;
        }

        private void OnRequestPaste()
        {
            // When focus is at webview2 component Keyboard.FocusedElement returns null so we interrupt the execution
            // with an early return
            var FocuseElement = Keyboard.FocusedElement;
            if (FocuseElement == null) return;

            var clipBoard = dynamoViewModel.Model.ClipBoard;

            var locatableModels = clipBoard.Where(item => item is NoteModel || item is NodeModel);
            var modelsExcludingConnectorPins = locatableModels.Where(model => !(model is ConnectorPinModel));
            if (modelsExcludingConnectorPins is null || modelsExcludingConnectorPins.Count() < 1) { return; }

            var modelBounds = modelsExcludingConnectorPins.Select(lm =>
                new Rect { X = lm.X, Y = lm.Y, Height = lm.Height, Width = lm.Width });

            // Find workspace view.
            var workspace = this.ChildOfType<WorkspaceView>();
            var workspaceBounds = workspace.GetVisibleBounds();

            // is at least one note/node located out of visible workspace part
            var outOfView = modelBounds.Any(m => !workspaceBounds.Contains(m));

            // If copied nodes are out of view, we paste their copies under mouse cursor or at the center of workspace.
            if (outOfView)
            {
                // If mouse is over workspace, paste copies under mouse cursor.
                if (workspace.IsMouseOver)
                {
                    dynamoViewModel.Model.Paste(Mouse.GetPosition(workspace.WorkspaceElements).AsDynamoType(), false);
                }
                else // If mouse is out of workspace view, then paste copies at the center.
                {
                    PasteNodeAtTheCenter(workspace);
                }

                return;
            }

            // All nodes are inside of workspace and visible for user.
            // Order them by CenterX and CenterY.
            var orderedItems = modelsExcludingConnectorPins.OrderBy(item => item.CenterX + item.CenterY);

            // Search for the rightmost item. It's item with the biggest X, Y coordinates of center.
            var rightMostItem = orderedItems.Last();
            // Search for the leftmost item. It's item with the smallest X, Y coordinates of center.
            var leftMostItem = orderedItems.First();

            // Compute shift so that left most item will appear at right most item place with offset.
            var shiftX = rightMostItem.X + rightMostItem.Width - leftMostItem.X;
            var shiftY = rightMostItem.Y - leftMostItem.Y;

            // Find new node bounds.
            var newNodeBounds = modelBounds
                .Select(node => new Rect(node.X + shiftX + workspace.ViewModel.Model.CurrentPasteOffset,
                                         node.Y + shiftY + workspace.ViewModel.Model.CurrentPasteOffset,
                                         node.Width, node.Height));

            outOfView = newNodeBounds.Any(node => !workspaceBounds.Contains(node));

            // If new node bounds appeare out of workspace view, we should paste them at the center.
            if (outOfView)
            {
                PasteNodeAtTheCenter(workspace);
                return;
            }

            var x = shiftX + modelsExcludingConnectorPins.Min(m => m.X);
            var y = shiftY + modelsExcludingConnectorPins.Min(m => m.Y);

            // All copied nodes are inside of workspace.
            // Paste them with little offset.           
            dynamoViewModel.Model.Paste(new Point2D(x, y));
        }

        /// <summary>
        /// Paste nodes at the center of workspace view.
        /// </summary>
        /// <param name="workspace">workspace view</param>
        private void PasteNodeAtTheCenter(WorkspaceView workspace)
        {
            var centerPoint = workspace.GetCenterPoint().AsDynamoType();
            dynamoViewModel.Model.Paste(centerPoint);
        }

        #region NodeViewCustomization

        private void LoadNodeViewCustomizations()
        {
            nodeViewCustomizationLibrary.Add(new CoreNodeViewCustomizations());
            foreach (var assem in dynamoViewModel.Model.Loader.LoadedAssemblies)
                nodeViewCustomizationLibrary.Add(new AssemblyNodeViewCustomizations(assem));
        }

        private void SubscribeNodeViewCustomizationEvents()
        {
            dynamoViewModel.Model.Loader.AssemblyLoaded += LoaderOnAssemblyLoaded;
            dynamoViewModel.NodeViewReady += ApplyNodeViewCustomization;
        }

        private void UnsubscribeNodeViewCustomizationEvents()
        {
            if (dynamoViewModel == null) return;

            dynamoViewModel.Model.Loader.AssemblyLoaded -= LoaderOnAssemblyLoaded;
            dynamoViewModel.NodeViewReady -= ApplyNodeViewCustomization;
        }

        private void ApplyNodeViewCustomization(object nodeView, EventArgs args)
        {
            var nodeViewImp = nodeView as NodeView;
            if (nodeViewImp != null)
            {
                nodeViewCustomizationLibrary.Apply(nodeViewImp);
            }
        }

        private void LoaderOnAssemblyLoaded(NodeModelAssemblyLoader.AssemblyLoadedEventArgs args)
        {
            nodeViewCustomizationLibrary.Add(new AssemblyNodeViewCustomizations(args.Assembly));
        }

        #endregion

        // Minimum overlap (in device-independent units) that the saved window must
        // share with a connected display's working area to be considered
        // recoverable by the user. Anything less is treated as off-screen.
        private const double MinVisibleWindowExtent = 100;

        // Size of the window used when the saved bounds cannot be restored.
        private const double DefaultWindowWidth = 1024;
        private const double DefaultWindowHeight = 768;

        /// <summary>
        /// Computes the bounds the main window should be restored to on startup.
        /// When the saved bounds still overlap a connected display, they are kept,
        /// but shrunk to fit the connected displays and shifted so the title bar
        /// lies inside the display the window mostly overlaps; this keeps the
        /// caption buttons, menu and resize grip reachable after a monitor is
        /// removed or replaced with a smaller one. Otherwise the window is centered
        /// in the fallback work area.
        /// </summary>
        /// <param name="savedBounds">Saved window bounds in device-independent units.</param>
        /// <param name="screenWorkAreas">Working areas of the connected displays in device-independent units.</param>
        /// <param name="fallbackWorkArea">Work area to center the window in when the saved bounds are not visible.</param>
        internal static Rect GetRestoredWindowBounds(Rect savedBounds, IEnumerable<Rect> screenWorkAreas, Rect fallbackWorkArea)
        {
            var workAreas = screenWorkAreas.ToList();
            if (!TryGetHostWorkArea(savedBounds, workAreas, out var hostWorkArea))
            {
                var width = Math.Min(DefaultWindowWidth, fallbackWorkArea.Width);
                var height = Math.Min(DefaultWindowHeight, fallbackWorkArea.Height);
                return new Rect(
                    fallbackWorkArea.Left + (fallbackWorkArea.Width - width) / 2,
                    fallbackWorkArea.Top + (fallbackWorkArea.Height - height) / 2,
                    width,
                    height);
            }

            // A window may legitimately span several displays, so the size and the
            // horizontal position are limited by the union of all displays, while the
            // title bar must lie inside the display that hosts most of the window.
            var desktop = Rect.Empty;
            foreach (var workArea in workAreas)
            {
                desktop.Union(workArea);
            }

            var restoredWidth = Math.Min(savedBounds.Width, desktop.Width);
            var restoredHeight = Math.Min(savedBounds.Height, desktop.Height);
            var restoredLeft = Math.Clamp(savedBounds.Left, desktop.Left, desktop.Right - restoredWidth);
            // The host overlap check already keeps the top at least
            // MinVisibleWindowExtent above the host's bottom edge.
            var restoredTop = Math.Max(savedBounds.Top, hostWorkArea.Top);

            return new Rect(restoredLeft, restoredTop, restoredWidth, restoredHeight);
        }

        /// <summary>
        /// Finds the working area that shares the largest overlap with the given
        /// bounds, provided that overlap is at least <see cref="MinVisibleWindowExtent"/>
        /// in both dimensions. A window without such an overlap is treated as
        /// off-screen, e.g. because the monitor it was saved on is no longer available.
        /// </summary>
        private static bool TryGetHostWorkArea(Rect bounds, IEnumerable<Rect> screenWorkAreas, out Rect hostWorkArea)
        {
            hostWorkArea = Rect.Empty;
            if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
            {
                return false;
            }

            var largestOverlapArea = 0.0;
            foreach (var workArea in screenWorkAreas)
            {
                var overlap = Rect.Intersect(workArea, bounds);
                if (overlap.IsEmpty ||
                    overlap.Width < MinVisibleWindowExtent ||
                    overlap.Height < MinVisibleWindowExtent)
                {
                    continue;
                }

                var overlapArea = overlap.Width * overlap.Height;
                if (overlapArea > largestOverlapArea)
                {
                    largestOverlapArea = overlapArea;
                    hostWorkArea = workArea;
                }
            }

            return !hostWorkArea.IsEmpty;
        }

        /// <summary>
        /// Returns the working areas of the connected displays, converted from the
        /// device pixels reported by <see cref="System.Windows.Forms.Screen"/> to the
        /// device-independent units used by WPF window bounds.
        /// </summary>
        private static List<Rect> GetScreenWorkAreas()
        {
            var scale = GetDeviceToDipScale();
            return System.Windows.Forms.Screen.AllScreens
                .Select(screen => new Rect(
                    screen.WorkingArea.Left * scale,
                    screen.WorkingArea.Top * scale,
                    screen.WorkingArea.Width * scale,
                    screen.WorkingArea.Height * scale))
                .ToList();
        }

        /// <summary>
        /// Returns the factor that converts the device pixels reported by
        /// <see cref="System.Windows.Forms.Screen"/> into the device-independent
        /// units used by WPF window bounds, derived from the primary monitor.
        /// Dynamo is System-DPI-aware, so Windows virtualizes every monitor's
        /// coordinates to this single system scale; the factor is therefore correct
        /// for all displays, not just the primary one. If Dynamo ever adopts
        /// Per-Monitor V2 awareness (where each display can have its own scale),
        /// this must be replaced with a per-monitor GetDpiForMonitor lookup.
        /// </summary>
        private static double GetDeviceToDipScale()
        {
            var primaryScreen = System.Windows.Forms.Screen.PrimaryScreen;
            if (primaryScreen == null || primaryScreen.Bounds.Width <= 0)
            {
                return 1.0;
            }

            return SystemParameters.PrimaryScreenWidth / primaryScreen.Bounds.Width;
        }

        private void DynamoView_LocationChanged(object sender, EventArgs e)
        {
            dynamoViewModel.Model.PreferenceSettings.WindowX = Left;
            dynamoViewModel.Model.PreferenceSettings.WindowY = Top;

            //When the Dynamo window is moved to another place we need to update the Steps location
            dynamoViewModel.MainGuideManager?.UpdateGuideStepsLocation();
            dynamoViewModel.ToastManager?.UpdateLocation();

            if (fileTrustWarningPopup != null && fileTrustWarningPopup.IsOpen)
            {
                fileTrustWarningPopup.UpdatePopupLocation();
            }

            UpdateGeometryScalingPopupLocation();
        }

        private void DynamoView_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            dynamoViewModel.Model.PreferenceSettings.WindowW = e.NewSize.Width;
            dynamoViewModel.Model.PreferenceSettings.WindowH = e.NewSize.Height;

            //When the Dynamo window size is changed then we need to update the Steps location
            if (dynamoViewModel.MainGuideManager != null)
            {
                dynamoViewModel.MainGuideManager.UpdateGuideStepsLocation();
            }

            if (fileTrustWarningPopup != null && fileTrustWarningPopup.IsOpen)
            {
                fileTrustWarningPopup.UpdatePopupLocation();
            }

            UpdateGeometryScalingPopupLocation();

            CalculateWindowThreshold();
        }

        /// <summary>
        /// Returns the sum of the width of the library, the width of the tabs from the workspace and the width of the shortcut toolbar.
        /// </summary>
        /// <returns></returns>
        internal double GetSumOfControlsWidth()
        {
            List<TabItem> tabItems = WpfUtilities.ChildrenOfType<TabItem>(WorkspaceTabs).ToList();
            double tabItemsWidth = tabItems.Count > 0 ? (double.IsNaN(tabItems[0].Width) ? 0 : tabItems[0].Width) * tabItems.Count : 0;
            return Convert.ToDouble(dynamoViewModel.LibraryWidth) + tabItemsWidth + toolBarRightMenuWidth + additionalWidth;
        }

        /// <summary>
        /// Calculates the Window threshold to display the text or only icons in the shortcut toolbar
        internal void CalculateWindowThreshold()
        {
            dynamoViewModel.OnWindowResized(dynamoViewModel.Model.PreferenceSettings.WindowW <= GetSumOfControlsWidth());
        }

        /// <summary>
        /// Calculates the Window minimum width bearing in mind the width of the controls and the current Window width, it's necessary to avoid the shortcut toolbar (gray) overlap the custom node tab (black)
        /// </summary>
        internal void CalculateWindowMinWidth()
        {
            if (dynamoViewModel.Model.PreferenceSettings.WindowW > DefaultMinWidth)
            {
                MinWidth = GetSumOfControlsWidth();
            }
            else
            {
                MinWidth = DefaultMinWidth;
            }

            CalculateWindowThreshold();
        }

        private void UpdateGeometryScalingPopupLocation()
        {
            var workspaceView = this.ChildOfType<WorkspaceView>();
            if (workspaceView != null && workspaceView.GeoScalingPopup != null)
            {
                workspaceView.GeoScalingPopup.UpdatePopupLocation();
            }
        }

        private void InitializeShortcutBar()
        {
            shortcutBar = new ShortcutToolbar(this.dynamoViewModel) { Name = "ShortcutToolbar" };

            var newScriptButton = new ShortcutBarItem
            {
                ShortcutToolTip = Wpf.Properties.Resources.DynamoViewToolbarNewButtonTooltip,
                ShortcutCommand = dynamoViewModel.NewHomeWorkspaceCommand,
                ShortcutCommandParameter = null,
                ImgNormalSource = "/DynamoCoreWpf;component/UI/Images/new_normal.png",
                ImgDisabledSource = "/DynamoCoreWpf;component/UI/Images/new_disabled.png",
                ImgHoverSource = "/DynamoCoreWpf;component/UI/Images/new_normal.png",
                Name = "New"
            };

            var openScriptButton = new ShortcutBarItem
            {
                ShortcutToolTip = Wpf.Properties.Resources.DynamoViewToolbarOpenButtonTooltip,
                ShortcutCommand = dynamoViewModel.ShowOpenDialogAndOpenResultCommand,
                ShortcutCommandParameter = null,
                ImgNormalSource = "/DynamoCoreWpf;component/UI/Images/open_normal.png",
                ImgDisabledSource = "/DynamoCoreWpf;component/UI/Images/open_disabled.png",
                ImgHoverSource = "/DynamoCoreWpf;component/UI/Images/open_normal.png",
                Name = "Open"
            };

            var saveButton = new ShortcutBarItem
            {
                ShortcutToolTip = Wpf.Properties.Resources.DynamoViewToolbarSaveButtonTooltip,
                ShortcutCommand = dynamoViewModel.ShowSaveDialogIfNeededAndSaveResultCommand,
                ShortcutCommandParameter = null,
                ImgNormalSource = "/DynamoCoreWpf;component/UI/Images/save_normal.png",
                ImgDisabledSource = "/DynamoCoreWpf;component/UI/Images/save_disabled.png",
                ImgHoverSource = "/DynamoCoreWpf;component/UI/Images/save_normal.png",
                Name = "Save"
            };

            var undoButton = new ShortcutBarItem
            {
                ShortcutToolTip = Wpf.Properties.Resources.DynamoViewToolbarUndoButtonTooltip,
                ShortcutCommand = dynamoViewModel.UndoCommand,
                ShortcutCommandParameter = null,
                ImgNormalSource = "/DynamoCoreWpf;component/UI/Images/undo_normal.png",
                ImgDisabledSource = "/DynamoCoreWpf;component/UI/Images/undo_disabled.png",
                ImgHoverSource = "/DynamoCoreWpf;component/UI/Images/undo_normal.png",
                Name = "Undo"
            };

            var redoButton = new ShortcutBarItem
            {
                ShortcutToolTip = Wpf.Properties.Resources.DynamoViewToolbarRedoButtonTooltip,
                ShortcutCommand = dynamoViewModel.RedoCommand,
                ShortcutCommandParameter = null,
                ImgNormalSource = "/DynamoCoreWpf;component/UI/Images/redo_normal.png",
                ImgDisabledSource = "/DynamoCoreWpf;component/UI/Images/redo_disabled.png",
                ImgHoverSource = "/DynamoCoreWpf;component/UI/Images/redo_normal.png",
                Name = "Redo"
            };

            shortcutBar.ShortcutBarItems.Add(newScriptButton);
            shortcutBar.ShortcutBarItems.Add(openScriptButton);
            shortcutBar.ShortcutBarItems.Add(saveButton);
            shortcutBar.ShortcutBarItems.Add(undoButton);
            shortcutBar.ShortcutBarItems.Add(redoButton);

            shortcutBarGrid.Children.Add(shortcutBar);
        }

        /// <summary>
        /// This method inserts an instance of "StartPageViewModel" into the 
        /// "startPageItemsControl", results of which displays the Start Page on 
        /// "DynamoView" through the list item's data template. This method also
        /// ensures that there is at most one item in the "startPageItemsControl".
        /// Only when this method is invoked the cost of initializing the start 
        /// page is incurred, when user opts to not display start page at start 
        /// up, then this method will not be called (therefore incurring no cost).
        /// </summary>
        /// <param name="isFirstRun">
        /// Indicates if it is the first time new Dynamo version runs.
        /// </param>
        private void InitializeStartPage(bool isFirstRun)
        {
            if (DynamoModel.IsTestMode) // No start screen in unit testing.
                return;

            if (startPage == null)
            {
                if (startPageItemsControl.Items.Count > 0)
                {
                    var message = "'startPageItemsControl' must be empty";
                    throw new InvalidOperationException(message);
                }

                startPage = new StartPageViewModel(dynamoViewModel, isFirstRun);
                startPageItemsControl.Items.Add(startPage);
            }
        }

        private void vm_RequestLayoutUpdate(object sender, EventArgs e)
        {
            Dispatcher.Invoke(new Action(UpdateLayout), DispatcherPriority.Render, null);
        }

        private void DynamoViewModelRequestViewOperation(ViewOperationEventArgs e)
        {
            if (dynamoViewModel.BackgroundPreviewViewModel.CanNavigateBackground == false)
                return;

            switch (e.ViewOperation)
            {
                case ViewOperationEventArgs.Operation.FitView:
                    if (dynamoViewModel.BackgroundPreviewViewModel != null)
                    {
                        dynamoViewModel.BackgroundPreviewViewModel.ZoomToFitCommand.Execute(null);
                        return;
                    }
                    BackgroundPreview?.View?.ZoomExtents();
                    break;

                case ViewOperationEventArgs.Operation.ZoomIn:
                    BackgroundPreview?.View?.AddZoomForce(-0.5);
                    break;

                case ViewOperationEventArgs.Operation.ZoomOut:
                    BackgroundPreview?.View?.AddZoomForce(0.5);
                    break;
            }
        }

        private void DynamoLoadedViewExtensionHandler(ViewLoadedParams loadedParams, IEnumerable<IViewExtension> extensions)
        {
            foreach (var ext in extensions)
            {
                try
                {
                    if (DisableExtensionWhenNoNetworkMode(ext.UniqueId, ext.Name, "loaded"))
                    {
                        continue;
                    }

                    // The extension is still allowed to run Loaded() below, so any UI it registers
                    // (menu items, toolbar buttons) stays visible; only the automatic re-open of a
                    // previously-open panel is skipped. Extensions that depend on IDSDK are expected to
                    // gate their own entry points via ViewLoadedParams.IsIDSDKInitialized.
                    //
                    // The IDSDK check runs first and, as a side effect, forces IDSDK initialization —
                    // so it must run before Loaded(). The MCP token-validation check is re-evaluated
                    // immediately before the re-open decision instead, since its Unknown state is
                    // deliberately re-probed on each call: if Loaded() is what causes the ADP wrapper
                    // to finish mapping, that must be reflected before deciding whether to re-open.
                    var idsdkNotInitialized = DisableExtensionWhenIDSDKNotInitialized(ext.UniqueId, ext.Name, "re-opened");

                    ext.Loaded(loadedParams);

                    if (!idsdkNotInitialized && !DisableExtensionWhenMcpTokenValidationUnavailable(ext.UniqueId, ext.Name))
                    {
                        ReOpenSavedExtensionOnDynamoStartup(ext);
                    }
                }
                catch (Exception exc)
                {
                    Log(ext.Name + ": " + exc.Message);
                }
            }
            EnsureGraphPropertiesBinding();
        }

        /// <summary>
        /// This method will re-open saved extension from last session,
        /// if the setting to remember last opened extensions was enabled.
        /// </summary>
        /// <param name="ext">Extension to be re-opened, if saved from last session.</param>
        private void ReOpenSavedExtensionOnDynamoStartup(IViewExtension ext)
        {
            var viewExtensionSettings = dynamoViewModel.PreferenceSettings.EnablePersistExtensions ? dynamoViewModel.PreferenceSettings.ViewExtensionSettings : null;
            if (viewExtensionSettings != null && viewExtensionSettings.Count > 0)
            {
                var setting = viewExtensionSettings.Find(s => s.UniqueId == ext.UniqueId);
                if (setting != null && setting.IsOpen)
                {
                    if (ext is ViewExtensionBase viewExtensionBase)
                    {
                        viewExtensionBase.ReOpen();
                    }
                }
            }
        }

        private void DynamoView_Loaded(object sender, EventArgs e)
        {
            // Do an initial load of the cursor collection
            CursorLibrary.GetCursor(CursorSet.ArcSelect);

            //Backing up IsFirstRun to determine whether to do certain action
            var isFirstRun = dynamoViewModel.Model.PreferenceSettings.IsFirstRun;

            // If first run, Collect Info Prompt will appear
            UsageReportingManager.Instance.CheckIsFirstRun(this, dynamoViewModel.BrandingResourceProvider);


            WorkspaceTabs.SelectedIndex = 0;
            dynamoViewModel = (DataContext as DynamoViewModel);
            dynamoViewModel.Model.RequestLayoutUpdate += vm_RequestLayoutUpdate;
            dynamoViewModel.RequestViewOperation += DynamoViewModelRequestViewOperation;
            dynamoViewModel.PostUiActivationCommand.Execute(null);

            // Initialize Guide Manager as a member on Dynamo ViewModel so other than guided tour,
            // other part of application can also leverage it.
            dynamoViewModel.ToastManager = new ToastManager(_this);
            dynamoViewModel.MainGuideManager = new GuidesManager(_this, dynamoViewModel);

            // Subscribes to Python-engine-upgrade toast requests from the ViewModel and
            // forwards them to GuidesManager on the UI thread
            dynamoViewModel.PythonEngineUpgradeToastRequested += OnPythonEngineUpgradeToastRequested;

            GuideFlowEvents.GuidedTourStart += GuideFlowEvents_GuidedTourStart;
            _timer.Stop();
            dynamoViewModel.Model.Logger.Log(String.Format(Wpf.Properties.Resources.MessageLoadingTime,
                                                                     _timer.Elapsed, dynamoViewModel.BrandingResourceProvider.ProductName));
            InitializeShortcutBar();
            InitializeStartPage(isFirstRun);

#if !__NO_SAMPLES_MENU
            LoadSamplesMenu();
#endif

            #region Package manager

            dynamoViewModel.RequestPackagePublishDialog += DynamoViewModelRequestPackageManager;
            dynamoViewModel.RequestPackageManagerSearchDialog += DynamoViewModelRequestShowPackageManagerSearch;
            dynamoViewModel.RequestPackageManagerDialog += DynamoViewModelRequestShowPackageManager;

            #endregion

            #region Node view injection

            // scan for node view overrides



            #endregion

            //FUNCTION NAME PROMPT
            dynamoViewModel.Model.RequestsFunctionNamePrompt += DynamoViewModelRequestsFunctionNamePrompt;

            //Preset Name Prompt
            dynamoViewModel.Model.RequestPresetsNamePrompt += DynamoViewModelRequestPresetNamePrompt;
            dynamoViewModel.RequestPresetsWarningPrompt += DynamoViewModelRequestPresetWarningPrompt;

            dynamoViewModel.RequestClose += DynamoViewModelRequestClose;
            dynamoViewModel.RequestSaveImage += DynamoViewModelRequestSaveImage;
            dynamoViewModel.RequestSave3DImage += DynamoViewModelRequestSave3DImage;
            dynamoViewModel.SidebarClosed += DynamoViewModelSidebarClosed;

            dynamoViewModel.Model.RequestTaskDialog += Controller_RequestTaskDialog;

            DynamoSelection.Instance.Selection.CollectionChanged += Selection_CollectionChanged;

            dynamoViewModel.RequestUserSaveWorkflow += DynamoViewModelRequestUserSaveWorkflow;

            dynamoViewModel.RequestPythonEngineChangeNotice += DynamoViewModel_RequestPythonEngineChangeNotice;

            dynamoViewModel.Model.ClipBoard.CollectionChanged += ClipBoard_CollectionChanged;

            //ABOUT WINDOW
            dynamoViewModel.RequestAboutWindow += DynamoViewModelRequestAboutWindow;

            dynamoViewModel.RequestShorcutToolbarLoaded += onRequestShorcutToolbarLoaded;

            LoadNodeViewCustomizations();
            SubscribeNodeViewCustomizationEvents();

            // Kick start the automation run, if possible.
            dynamoViewModel.BeginCommandPlayback(this);

            sharedViewExtensionLoadedParams = new ViewLoadedParams(this, dynamoViewModel);
            this.DynamoLoadedViewExtensionHandler(sharedViewExtensionLoadedParams, viewExtensionManager.ViewExtensions);

            BackgroundPreview = new Watch3DView { Name = BackgroundPreviewName };
            background_grid.Children.Add(BackgroundPreview);
            BackgroundPreview.DataContext = dynamoViewModel.BackgroundPreviewViewModel;
            var vizBinding = new Binding
            {
                Source = dynamoViewModel.BackgroundPreviewViewModel,
                Path = new PropertyPath("Active"),
                Mode = BindingMode.TwoWay,
                Converter = new BooleanToVisibilityConverter()
            };
            BackgroundPreview.SetBinding(VisibilityProperty, vizBinding);

            TrackStartupAnalytics();

            // In native host scenario (e.g. Revit), the InCanvasSearchControl.OnRequestShowInCanvasSearch
            // will not work. Instead, we have to check if the Owner Window (DynamoView) is deactivated or not.

            if (!string.IsNullOrEmpty(DynamoModel.HostAnalyticsInfo.HostName))
            {
                this.Deactivated += (s, args) => { HidePopupWhenWindowDeactivated(null); };
            }

            // Load the new HomePage
            LoadHomePage();

            loaded = true;
        }

        // Add the HomePage to the DynamoView once its loaded
        private void LoadHomePage()
        {
            if (homePage == null && (startPage != null))
            {
                try
                {
                    homePage = new UI.Views.HomePage();
                    homePage.DataContext = startPage;

                    var visibilityBinding = new System.Windows.Data.Binding
                    {
                        RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(DynamoView), 1),
                        Path = new PropertyPath("DataContext.ShowStartPage"),
                        Mode = BindingMode.OneWay,
                        Converter = new BooleanToVisibilityConverter(),
                        UpdateSourceTrigger = UpdateSourceTrigger.Explicit
                    };

                    BindingOperations.SetBinding(homePage, UIElement.VisibilityProperty, visibilityBinding);

                    this.newHomePageContainer.Children.Add(homePage);
                }
                catch (Exception ex)
                {
                    Log(ex.Message);
                }
            }
        }

        /// <summary>
        /// Assign the value to the toolBarRightMenuWidth when the ShortcutToolbar is loaded
        /// </summary>
        /// <param name="rightMenuActualWidth"></param>
        private void onRequestShorcutToolbarLoaded(double rightMenuActualWidth)
        {
            toolBarRightMenuWidth = rightMenuActualWidth;
        }

        private void GuideFlowEvents_GuidedTourStart(GuidedTourStateEventArgs args)
        {
            if (sidebarGrid.Visibility != Visibility.Visible || sidebarGrid.ActualWidth < 2)
            {
                OnCollapsedLeftSidebarClick(null, null);
            }
        }

        /// <summary>
        /// Close Popup when the Dynamo window is not in the foreground.
        /// </summary>
        private void HidePopupWhenWindowDeactivated(object obj)
        {
            var workspace = this.ChildOfType<WorkspaceView>();
            if (workspace != null)
                workspace.HideAllPopUp(obj);
        }

        private void TrackStartupAnalytics()
        {
            if (!Analytics.ReportingAnalytics) return;

            string packages = string.Empty;
            var pkgExtension = dynamoViewModel.Model.GetPackageManagerExtension();
            if (pkgExtension != null)
            {
                packages = pkgExtension.PackageLoader.LocalPackages
                    .Select(p => string.Format("{0} {1}", p.Name, p.VersionName))
                    .Aggregate(String.Empty, (x, y) => string.Format("{0}, {1}", x, y));
            }
            Analytics.TrackTimedEvent(Categories.Performance, Actions.ViewStartup.ToString(), dynamoViewModel.Model.stopwatch.Elapsed, packages);
        }

        /// <summary>
        /// Call this method to optionally bring up terms of use dialog. User 
        /// needs to accept terms of use before any packages can be downloaded 
        /// from package manager.
        /// </summary>
        /// <returns>Returns true if the terms of use for downloading a package 
        /// is accepted by the user, or false otherwise. If this method returns 
        /// false, then download of package should be terminated.</returns>
        /// 
        private bool DisplayTermsOfUseForAcceptance()
        {
            var prefSettings = dynamoViewModel.Model.PreferenceSettings;
            if (prefSettings.PackageDownloadTouAccepted)
                return true; // User accepted the terms of use.

            prefSettings.PackageDownloadTouAccepted = TermsOfUseHelper.ShowTermsOfUseDialog(false, null, _this);

            // User may or may not accept the terms.
            return prefSettings.PackageDownloadTouAccepted;
        }

        private void DynamoView_Unloaded(object sender, RoutedEventArgs e)
        {
            UnsubscribeNodeViewCustomizationEvents();
        }

        private void DynamoViewModelRequestAboutWindow(DynamoViewModel model)
        {
            var aboutWindow = model.BrandingResourceProvider.CreateAboutBox(model);
            aboutWindow.Owner = this;
            aboutWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            aboutWindow.ShowDialog();
        }

        private PublishPackageView _pubPkgView;

        private void DynamoViewModelRequestPackageManager(PublishPackageViewModel model)
        {
            if (packageManagerWindow == null)
            {
                if (_pkgSearchVM == null)
                {
                    _pkgSearchVM = new PackageManagerSearchViewModel(dynamoViewModel.PackageManagerClientViewModel);
                }

                if (_pkgVM == null)
                {
                    _pkgVM = new PackageManagerViewModel(dynamoViewModel, _pkgSearchVM);
                }

                packageManagerWindow = new PackageManagerView(this, _pkgVM)
                {
                    Owner = this,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                };

                // setting the owner to the packageManagerWindow will centralize promts originating from the Package Manager
                dynamoViewModel.Owner = packageManagerWindow;

                packageManagerWindow.Closed += HandlePackageManagerWindowClosed;
                packageManagerWindow.Show();

                if (packageManagerWindow.IsLoaded && IsLoaded) packageManagerWindow.Owner = this;
            }
            if (_pkgVM != null)
            {
                _pkgVM.PublishPackageViewModel = model;
            }

            packageManagerWindow.Focus();
            packageManagerWindow.Navigate(Wpf.Properties.Resources.PackageManagerPublishTab);
        }

        private PackageManagerSearchView _searchPkgsView;
        private PackageManagerSearchViewModel _pkgSearchVM;
        private PackageManagerViewModel _pkgVM;

        private void DynamoViewModelRequestShowPackageManagerSearch(object s, EventArgs e)
        {
            if (!DisplayTermsOfUseForAcceptance())
                return; // Terms of use not accepted.

            var cmd = Analytics.TrackTaskCommandEvent("SearchPackage");

            // The package search view model is shared and can be shared by resources at the moment
            // If it hasn't been initialized yet, we do that here
            if (_pkgSearchVM == null)
            {
                _pkgSearchVM = new PackageManagerSearchViewModel(dynamoViewModel.PackageManagerClientViewModel);
            }
            else
            {
                _pkgSearchVM.InitializeLuceneForPackageManager();
            }

            if (_searchPkgsView == null)
            {
                _searchPkgsView = new PackageManagerSearchView(_pkgSearchVM)
                {
                    Owner = this,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                };

                _searchPkgsView.Closed += (sender, args) => { _searchPkgsView = null; Analytics.EndTaskCommandEvent(cmd); };
                _searchPkgsView.Show();

                if (_searchPkgsView.IsLoaded && IsLoaded) _searchPkgsView.Owner = this;
            }

            _searchPkgsView.Focus();
            _pkgSearchVM.RefreshAndSearchAsync();
        }

        private void ClipBoard_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            dynamoViewModel.CopyCommand.RaiseCanExecuteChanged();
            dynamoViewModel.PasteCommand.RaiseCanExecuteChanged();
        }

        private void DynamoViewModelRequestUserSaveWorkflow(object sender, WorkspaceSaveEventArgs e)
        {
            var dialogText = "";
            // If the file is read only, display a different message.
            if (e.Workspace.IsReadOnly)
            {
                dialogText = String.Format(Dynamo.Wpf.Properties.Resources.MessageConfirmToSaveReadOnlyCustomNode, e.Workspace.FileName);
            }
            else
            {
                if (e.Workspace is CustomNodeWorkspaceModel)
                {
                    dialogText = String.Format(Dynamo.Wpf.Properties.Resources.MessageConfirmToSaveCustomNode, e.Workspace.Name);
                }
                else // home workspace
                {
                    if (string.IsNullOrEmpty(e.Workspace.FileName))
                    {
                        dialogText = Dynamo.Wpf.Properties.Resources.MessageConfirmToSaveHomeWorkSpace;
                    }
                    else
                    {
                        dialogText = String.Format(Dynamo.Wpf.Properties.Resources.MessageConfirmToSaveNamedHomeWorkSpace, Path.GetFileName(e.Workspace.FileName));
                    }
                }
            }

            // Show the one-time Python Engine Change notification for the workspace
            var ws = dynamoViewModel.Model.CurrentWorkspace;
            var prefSettings = dynamoViewModel.Model.PreferenceSettings;

            if (!ws.HasShownPythonAutoMigrationNotification
                && ws.ShowPythonAutoMigrationNotifications
                && prefSettings.ShowPythonAutoMigrationNotifications)
            {
                var cancelFirstDialogBox = ShowPythonEngineChangeNoticeAndMarkIfProceed();
                if (cancelFirstDialogBox)
                {
                    e.Success = false;
                    return;
                }
            }

            var buttons = e.AllowCancel ? MessageBoxButton.YesNoCancel : MessageBoxButton.YesNo;
            var result = MessageBoxService.Show(this, dialogText,
                Dynamo.Wpf.Properties.Resources.UnsavedChangesMessageBoxTitle,
                buttons, MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                // If the file is read-only, redirect yes to save-as.
                if (e.Workspace.IsReadOnly)
                    dynamoViewModel.ShowSaveDialogAndSaveResult(e.Workspace);
                else
                    e.Success = dynamoViewModel.ShowSaveDialogIfNeededAndSave(e.Workspace);
            }
            else if (result == MessageBoxResult.No)
            {
                //return true;
                e.Success = true;
            }
            else
            {
                e.Success = false;
            }
        }

        private void DynamoViewModel_RequestPythonEngineChangeNotice(object sender, CancelEventArgs e)
        {
            e.Cancel = ShowPythonEngineChangeNoticeAndMarkIfProceed();
        }

        private bool ShowPythonEngineChangeNoticeAndMarkIfProceed()
        {
            var ws = dynamoViewModel.Model.CurrentWorkspace;
            if (!(ws is HomeWorkspaceModel) && !(string.IsNullOrEmpty(ws?.FileName)) && ws.HasShownPythonAutoMigrationNotification) return false;

            bool dontShowAgain;

            var result = DynamoMessageBox.ShowWithCheckbox(
                owner: this,
                messageBoxText: Res.CPython3EngineNotificationMessageBoxText,
                caption: Res.CPython3EngineNotificationMessageBoxHeader,
                button: MessageBoxButton.YesNo,
                buttonNames: new[] { Res.GenericTaskDialogOptionOK, Res.LearnMore },
                icon: MessageBoxImage.Information,
                checkboxText: Res.MessageBoxDontShowAgainLabel,
                isChecked: out dontShowAgain);

            // Update preference to not show again if checked
            dynamoViewModel.Model.PreferenceSettings.ShowPythonAutoMigrationNotifications = !dontShowAgain;

            // First button (Yes) is "OK"
            if (result == MessageBoxResult.Yes)
            {
                ws.HasShownPythonAutoMigrationNotification = true;
                return false;
            }
            // Second button (No) is "Learn more"
            else if (result == MessageBoxResult.No)
            {
                Process.Start(new ProcessStartInfo(Res.CPython3EngineUpgradeLearnMoreUri) { UseShellExecute = true });
                return true;
            }
            return false;
        }

        private void Selection_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            dynamoViewModel.CopyCommand.RaiseCanExecuteChanged();
            dynamoViewModel.PasteCommand.RaiseCanExecuteChanged();
            dynamoViewModel.NodeFromSelectionCommand.RaiseCanExecuteChanged();
        }

        private void Controller_RequestTaskDialog(object sender, TaskDialogEventArgs e)
        {
            var taskDialog = new UI.Prompts.GenericTaskDialog(e);
            taskDialog.ShowDialog();
        }

        private void DynamoViewModelRequestSaveImage(object sender, ImageSaveEventArgs e)
        {
            var workspace = this.ChildOfType<WorkspaceView>();

            // No messages here: DynamoViewModel.SaveImage shows them, and callers that raise this event directly expect none
            e.ExportResult = workspace.SaveWorkspaceImage(e.Path);
            e.Success = e.ExportResult == WorkspaceView.ExportImageResult.IsValidAsImage;
        }

        private void DynamoViewModelRequestSave3DImage(object sender, ImageSaveEventArgs e)
        {
            var dpiX = 0.0;
            var dpiY = 0.0;

            // dpi aware, otherwise incorrect images are created
            try
            {
                var scale = VisualTreeHelper.GetDpi(this);
                dpiX = scale.PixelsPerInchX;
                dpiY = scale.PixelsPerInchY;
            }
            catch (Exception ex)
            {
                Log(ex.ToString());

                dpiX = 96;
                dpiY = 96;
            }

            if (BackgroundPreview == null)
            {
                e.Success = false;
                return;
            }
            var bitmapSource = BackgroundPreview.View.RenderBitmap();
            // this image only really needs 24bits per pixel but to match previous implementation we'll use 32bit images.
            var rtBitmap = new RenderTargetBitmap(bitmapSource.PixelWidth, bitmapSource.PixelHeight, dpiX, dpiY, PixelFormats.Pbgra32);
            rtBitmap.Render(BackgroundPreview.View);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtBitmap));

            if (File.Exists(e.Path))
            {
                File.Delete(e.Path);
            }

            using (var stream = File.Create(e.Path))
            {
                encoder.Save(stream);
            }
        }

        private void DynamoViewModelRequestClose(object sender, EventArgs e)
        {
            Close();
        }

        private void DynamoViewModelSidebarClosed(object sender, EventArgs e)
        {
            LibraryClicked(sender, e);
        }

        /// <summary>
        /// Handles the request for the presentation of the function name prompt
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void DynamoViewModelRequestsFunctionNamePrompt(object sender, FunctionNamePromptEventArgs e)
        {
            ShowNewFunctionDialog(e);
        }

        /// <summary>
        /// Presents the function name dialogue. Returns true if the user enters
        /// a function name and category.
        /// </summary>
        /// <param name="e"></param>
        /// <returns></returns>
        internal void ShowNewFunctionDialog(FunctionNamePromptEventArgs e)
        {
            var elements = dynamoViewModel.Model.SearchModel.Entries;

            // Unique package and custom node categories
            var allCategories = getUniqueAddOnCategories(elements);

            var dialog = new FunctionNamePrompt(allCategories)
            {
                categoryBox = { Text = e.Category },
                DescriptionInput = { Text = e.Description },
                nameBox = { Text = e.Name },
                Owner = this,
            };

            if (e.CanEditName)
            {
                dialog.nameBox.Visibility = Visibility.Visible;
            }
            else
            {
                dialog.nameBox.Visibility = Visibility.Collapsed;
            }

            if (dialog.ShowDialog() != true)
            {
                e.Success = false;
                return;
            }

            e.Name = dialog.Text;
            e.Category = dialog.Category;
            e.Description = dialog.Description;

            e.Success = true;
        }

        /// <summary>
        /// Helper function returns enum containing all unique package and custom node categories including all nested levels
        /// </summary>
        /// <param name="elements"></param>
        /// <returns></returns>
        public static IEnumerable<string> getUniqueAddOnCategories(IEnumerable<NodeSearchElement> elements)
        {
            List<string> addOns = new List<string>();
            foreach (var element in elements)
            {
                // Only include packages and custom nodes
                if (element.ElementType.HasFlag(ElementTypes.Packaged) || element.ElementType.HasFlag(ElementTypes.CustomNode))
                {
                    // Ordered list of all categories for the search element including all nested categories
                    var allAddOns = element.Categories.ToList();

                    string category = "";

                    // Construct all categories levels for the element starting at the top level
                    for (int i = 0; i < allAddOns.Count; i++)
                    {
                        // Append nested categories for the given element
                        if (i != 0)
                        {
                            category += "." + allAddOns[i];
                            addOns.Add(category);
                        }
                        // The first list item is the package/custom nodes top level category
                        else
                        {
                            category += allAddOns[i];
                            addOns.Add(allAddOns[i]);
                        }
                    }
                }
            }

            return addOns.Distinct();
        }

        /// <summary>
        /// Handles the request for the presentation of the preset name prompt
        /// </summary>
        /// <param name="e">a parameter object contains default Name and Description,
        /// and Success bool returned from the dialog</param>
        private void DynamoViewModelRequestPresetNamePrompt(PresetsNamePromptEventArgs e)
        {
            ShowNewPresetDialog(e);
        }

        private void DynamoViewModelRequestPresetWarningPrompt()
        {
            ShowPresetWarning();
        }

        /// <summary>
        /// Presents the preset name dialogue. sets eventargs.Success to true if the user enters
        /// a preset name/timestamp and description.
        /// </summary>
        internal void ShowNewPresetDialog(PresetsNamePromptEventArgs e)
        {
            string error = "";

            do
            {
                var dialog = new PresetPrompt()
                {
                    DescriptionInput = { Text = e.Description },
                    nameView = { Text = "" },
                    nameBox = { Text = e.Name },
                    // center the prompt
                    Owner = this,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                };


                if (dialog.ShowDialog() != true)
                {
                    e.Success = false;
                    return;
                }

                if (String.IsNullOrEmpty(dialog.Text))
                {
                    //if the name is empty, then default to the current time
                    e.Name = System.DateTime.Now.ToString();
                    break;
                }
                else
                {
                    error = "";
                }

                e.Name = dialog.Text;
                e.Description = dialog.Description;

            } while (!error.Equals(""));

            e.Success = true;
        }

        private void ShowPresetWarning()
        {
            var newDialog = new PresetOverwritePrompt()
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Text = Wpf.Properties.Resources.PresetWarningMessage,
                IsCancelButtonVisible = Visibility.Collapsed
            };

            newDialog.ShowDialog();
        }

        private bool PerformShutdownSequenceOnViewModel()
        {
            // Test cases that make use of views (e.g. recorded tests) have 
            // their own tear down logic as part of the test set-up (mainly 
            // because DynamoModel should stay long enough for verification
            // code to verify data much later than the window closing).
            // 
            if (DynamoModel.IsTestMode)
                return false;

            var sp = new DynamoViewModel.ShutdownParams(
                shutdownHost: false,
                allowCancellation: true,
                closeDynamoView: false);

            if (dynamoViewModel.PerformShutdownSequence(sp))
            {
                //Shutdown wasn't cancelled
                SizeChanged -= DynamoView_SizeChanged;
                LocationChanged -= DynamoView_LocationChanged;
                MouseLeftButtonDown -= DynamoView_MouseLeftButtonDown;
                return true;
            }
            else
            {
                //Shutdown was canceled
                return false;
            }
        }

        private void WindowClosing(object sender, CancelEventArgs e)
        {
            SaveExtensionsState();

            if (!PerformShutdownSequenceOnViewModel() && !DynamoModel.IsTestMode)
            {
                e.Cancel = true;
            }
            else
            {
                isPSSCalledOnViewModelNoCancel = true;
            }
        }

        /// <summary>
        /// Saves the state of currently displayed extension windows and tabs. This is needed because the closing event is
        /// not called on child windows: https://docs.microsoft.com/en-us/dotnet/api/system.windows.window.closing
        /// </summary>
        private void SaveExtensionsState()
        {
            //loop over all active extension windows and tabs.
            foreach (var window in ExtensionWindows.Values)
            {
                SaveExtensionWindowSettings(window);
                SaveExtensionOpenState(window);
            }
            //for any new extensions that are opened for the first time
            foreach (var tab in dynamoViewModel.SideBarTabItems)
            {
                SaveExtensionOpenState(tab);
            }
            //update open state of all existing view extension in setting, if option to remember extensions is enabled in preferences
            var settings = dynamoViewModel.PreferenceSettings.ViewExtensionSettings;
            foreach (var setting in settings)
            {
                if (!dynamoViewModel.SideBarTabItems.Any(e => e.Uid == setting.UniqueId) && !ExtensionWindows.Values.Any(e => e.Uid == setting.UniqueId))
                {
                    setting.IsOpen = false;
                }
            }
        }
        //This method is to ensure that the extensions states are correctly saved for newly added extensions.
        private void SaveExtensionOpenState(object o)
        {
            if (!dynamoViewModel.PreferenceSettings.EnablePersistExtensions || o == null) return;

            var extId = string.Empty;
            switch (o)
            {
                case TabItem t:
                    extId = t.Uid;
                    break;
                case ExtensionWindow w:
                    extId = w.Uid;
                    break;
                default:
                    Log("Incorrect extension type, could not save extension state.");
                    break;
            }

            if (string.IsNullOrEmpty(extId)) return;

            var setting = dynamoViewModel.Model.PreferenceSettings.ViewExtensionSettings?.Find(ext => ext.UniqueId == extId);
            if (setting != null)
            {
                setting.IsOpen = true;
            }
        }

        private void WindowClosed(object sender, EventArgs e)
        {
            //There will be chances that WindowsClosed is called but WindowClosing is not called.
            //This is to ensure PerformShutdownSequence is always called on the view model.
            if (!isPSSCalledOnViewModelNoCancel)
            {
                PerformShutdownSequenceOnViewModel();
            }

            // Force application shutdown when dynamo (in standalone mode) is closed, to prevent process hanging
            bool isStandaloneMode = string.IsNullOrEmpty(DynamoModel.HostAnalyticsInfo.HostName);

            if (!DynamoModel.IsTestMode && isStandaloneMode && Application.Current != null)
            {
                try
                {
                    Application.Current.Shutdown();
                }
                catch (Exception ex)
                {
                    Log($"Error during Application.Shutdown: {ex.Message}. Forcing process exit.");
                    Environment.Exit(0);
                }
            }

            dynamoViewModel.Model.RequestLayoutUpdate -= vm_RequestLayoutUpdate;
            dynamoViewModel.RequestViewOperation -= DynamoViewModelRequestViewOperation;

            //PACKAGE MANAGER
            dynamoViewModel.RequestPackagePublishDialog -= DynamoViewModelRequestPackageManager;
            dynamoViewModel.RequestPackageManagerSearchDialog -= DynamoViewModelRequestShowPackageManagerSearch;

            //FUNCTION NAME PROMPT
            dynamoViewModel.Model.RequestsFunctionNamePrompt -= DynamoViewModelRequestsFunctionNamePrompt;

            //Preset Name Prompt
            dynamoViewModel.Model.RequestPresetsNamePrompt -= DynamoViewModelRequestPresetNamePrompt;
            dynamoViewModel.RequestPresetsWarningPrompt -= DynamoViewModelRequestPresetWarningPrompt;

            dynamoViewModel.RequestClose -= DynamoViewModelRequestClose;
            dynamoViewModel.RequestSaveImage -= DynamoViewModelRequestSaveImage;
            dynamoViewModel.RequestSave3DImage -= DynamoViewModelRequestSave3DImage;

            dynamoViewModel.SidebarClosed -= DynamoViewModelSidebarClosed;

            DynamoSelection.Instance.Selection.CollectionChanged -= Selection_CollectionChanged;

            dynamoViewModel.RequestUserSaveWorkflow -= DynamoViewModelRequestUserSaveWorkflow;
            GuideFlowEvents.GuidedTourStart -= GuideFlowEvents_GuidedTourStart;

            dynamoViewModel.RequestPythonEngineChangeNotice -= DynamoViewModel_RequestPythonEngineChangeNotice;
            dynamoViewModel.PythonEngineUpgradeToastRequested -= OnPythonEngineUpgradeToastRequested;

            if (graphPropsExtensionMenuItem != null)
            {
                graphPropsExtensionMenuItem.Checked -= OnGraphMetadataChecked;
                graphPropsExtensionMenuItem.Unchecked -= OnGraphMetadataUnchecked;
            }

            if (dynamoViewModel.Model != null)
            {
                dynamoViewModel.Model.RequestTaskDialog -= Controller_RequestTaskDialog;
                dynamoViewModel.Model.ClipBoard.CollectionChanged -= ClipBoard_CollectionChanged;
            }

            //ABOUT WINDOW
            dynamoViewModel.RequestAboutWindow -= DynamoViewModelRequestAboutWindow;

            //first all view extensions have their shutdown methods called
            //when this view is finally disposed, dispose will be called on them.
            foreach (var ext in viewExtensionManager.ViewExtensions)
            {
                if (ext is ILogSource logSource)
                {
                    logSource.MessageLogged -= Log;
                }

                if (ext is INotificationSource notificationSource)
                {
                    notificationSource.NotificationLogged -= LogNotification;
                }

                try
                {
                    ext.Shutdown();
                }
                catch (Exception exc)
                {
                    Log($"{ext.Name} :  {exc.Message} during shutdown");
                }
            }


            viewExtensionManager.MessageLogged -= Log;
            BackgroundPreview = null;
            background_grid.Children.Clear();

            //COMMANDS
            this.dynamoViewModel.RequestPaste -= OnRequestPaste;
            this.dynamoViewModel.RequestCloseHomeWorkSpace -= OnRequestCloseHomeWorkSpace;
            this.dynamoViewModel.RequestReturnFocusToView -= OnRequestReturnFocusToView;
            this.dynamoViewModel.Model.WorkspaceSaving -= OnWorkspaceSaving;
            this.dynamoViewModel.Model.WorkspaceOpened -= OnWorkspaceOpened;
            this.dynamoViewModel.Model.WorkspaceAdded -= OnWorkspaceAdded;
            this.dynamoViewModel.Model.WorkspaceHidden -= OnWorkspaceHidden;
            this.dynamoViewModel.RequestEnableShortcutBarItems -= DynamoViewModel_RequestEnableShortcutBarItems;
            this.dynamoViewModel.RequestExportWorkSpaceAsImage -= OnRequestExportWorkSpaceAsImage;
            this.dynamoViewModel.RequestShorcutToolbarLoaded -= onRequestShorcutToolbarLoaded;
            this.dynamoViewModel.ShowGraphPropertiesRequested -= DynamoViewModel_ShowGraphPropertiesRequested;
            PythonEngineManager.Instance.AvailableEngines.CollectionChanged -= OnPythonEngineListUpdated;

            if (homePage != null)
            {
                RemoveHomePage();
            }

            this.Dispose();
            sharedViewExtensionLoadedParams?.Dispose();
            this._pkgSearchVM?.Dispose();
            this._pkgVM?.Dispose();
        }

        // Remove the HomePage from the visual tree and dispose of its resources
        private void RemoveHomePage()
        {
            this.newHomePageContainer.Children.Remove(homePage);
            this.homePage.Dispose();
        }

        // the key press event is being intercepted before it can get to
        // the active workspace. This code simply grabs the key presses and
        // passes it to the current workspace
        private void DynamoView_KeyDown(object sender, KeyEventArgs e)
        {
            Analytics.TrackActivityStatus(HeartBeatType.User.ToString());

            if (e.Key == Key.Enter && TryFocusSelectedNodeAIReview())
            {
                e.Handled = true;
                return;
            }

            if (e.Key != Key.Escape) return;

            // A new press starts fresh, even if the last release never reached the window
            if (!e.IsRepeat) escClearedAIHighlight = false;

            // Escape-hold starts geometry preview (nodes fade). Never do that while typing
            // in a code block / AvalonEdit / text box — PreviewKeyDown Handled alone is not
            // reliable here because this handler does not go through KeyBindings.
            if (IsKeyboardFocusInTextEditor(e.OriginalSource as DependencyObject))
                return;

            // Esc while hovering a node with a halo or badge clears its AI highlight (and the rest of the
            // selection's, if the node is selected), but only when Esc has no other job. Controls that use
            // Esc themselves (combo boxes, menus, text boxes) handle it before it gets here.
            if (escClearedAIHighlight || TryClearHoveredAIHighlight())
            {
                e.Handled = true;
                return;
            }

            if (!IsMouseOver) return;

            var vm = dynamoViewModel.BackgroundPreviewViewModel;


            // ESC key to navigate has long lag on some machines.
            // This issue was caused by using KeyEventArgs.IsRepeated API
            // In order to fix this we need to use our own extension method DelayInvoke to determine
            // whether ESC key is being held down or not
            if (!IsEscKeyPressed && !vm.NavigationKeyIsDown)
            {
                IsEscKeyPressed = true;
                dynamoViewModel.UIDispatcher.DelayInvoke(navigationInterval, () =>
                {
                    // Re-check focus: editor may still be focused after the delay.
                    if (IsEscKeyPressed && !IsKeyboardFocusInTextEditor(null))
                    {
                        vm.NavigationKeyIsDown = true;
                    }
                });
            }

            else
            {
                vm.CancelNavigationState();
            }

            e.Handled = true;
        }

        /// <summary>
        /// Enter on the canvas with a node the AI Assistant placed or modified selected: moves
        /// keyboard focus to that node's AI badge, the way into its review by keyboard (see
        /// <see cref="NodeView.FocusAIReview"/>). Does nothing while a text box or other control has
        /// focus, so Enter keeps its meaning there.
        /// </summary>
        /// <returns>True if focus moved to a badge.</returns>
        internal bool TryFocusSelectedNodeAIReview()
        {
            if (Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None) return false;

            // The canvas has focus when the window or one of its focus-holding grids has it
            var focused = Keyboard.FocusedElement;
            if (!ReferenceEquals(focused, this) && !ReferenceEquals(focused, FocusableGrid)
                && !ReferenceEquals(focused, mainGrid))
            {
                return false;
            }

            // Skip walking the canvas unless a selected node has an AI change to review
            if (!Dynamo.Selection.DynamoSelection.Instance.Selection
                .OfType<Dynamo.Graph.Nodes.NodeModel>().Any(node => node.AIChange != null))
            {
                return false;
            }

            var nodeView = this.ChildrenOfType<NodeView>()
                .FirstOrDefault(view => view.ViewModel?.IsSelected == true && view.ViewModel.ShowAIBadge);

            return nodeView?.FocusAIReview() == true;
        }

        /// <summary>
        /// True when keyboard focus is inside a code/text editor so Escape must not
        /// start background geometry navigation.
        /// </summary>
        private bool IsKeyboardFocusInTextEditor(DependencyObject originalSource)
        {
            if (IsDependencyObjectInTextEditor(originalSource))
                return true;

            if (IsDependencyObjectInTextEditor(Keyboard.FocusedElement as DependencyObject))
                return true;

            // Fallback when FocusedElement is an unexpected host inside the editor chrome
            return this.ChildrenOfType<CodeCompletionEditor>().Any(editor => editor.IsKeyboardFocusWithin);
        }

        private static bool IsDependencyObjectInTextEditor(DependencyObject current)
        {
            while (current != null)
            {
                if (current is CodeCompletionEditor ||
                    current is ICSharpCode.AvalonEdit.Editing.TextArea ||
                    current is TextEditor ||
                    current is TextBoxBase)
                {
                    return true;
                }

                DependencyObject parent = null;
                if (current is Visual || current is System.Windows.Media.Media3D.Visual3D)
                {
                    parent = VisualTreeHelper.GetParent(current);
                }
                if (parent == null)
                {
                    parent = LogicalTreeHelper.GetParent(current);
                }
                current = parent;
            }

            return false;
        }

        private bool TryClearHoveredAIHighlight()
        {
            var workspace = dynamoViewModel.CurrentSpaceViewModel;

            // Esc first cancels a wire drag, pan or orbit, and drives 3D navigation
            if (workspace == null || !workspace.IsInIdleState || IsEscKeyPressed
                || dynamoViewModel.BackgroundPreviewViewModel?.CanNavigateBackground == true)
            {
                return false;
            }

            var focused = Keyboard.FocusedElement;
            if (focused is TextBoxBase || focused is ICSharpCode.AvalonEdit.Editing.TextArea)
            {
                return false;
            }

            if (!workspace.ClearHoveredAIHighlight())
            {
                return false;
            }

            escClearedAIHighlight = true;
            return true;
        }

        private void DynamoView_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;

            if (escClearedAIHighlight)
            {
                escClearedAIHighlight = false;
                IsEscKeyPressed = false;
                e.Handled = true;
                return;
            }

            IsEscKeyPressed = false;
            if (dynamoViewModel.BackgroundPreviewViewModel.CanNavigateBackground)
            {
                dynamoViewModel.BackgroundPreviewViewModel.NavigationKeyIsDown = false;
                // Release any mouse capture held by the 3D preview viewport
                // (e.g., during a right-click orbit gesture) so the orbit wheel
                // indicator disappears immediately when returning to graph view.
                BackgroundPreview?.ReleaseViewportMouseCapture();
                dynamoViewModel.EscapeCommand.Execute(null);
                e.Handled = true;
            }
        }

        private void WorkspaceTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (dynamoViewModel != null)
            {
                int workspace_index = dynamoViewModel.CurrentWorkspaceIndex;

                //this condition is added for shutdown when we are clearing
                //the workspace collection
                if (workspace_index == -1) return;

                var workspace_vm = dynamoViewModel.Workspaces[workspace_index];
                workspace_vm.Model.OnCurrentOffsetChanged(this, new PointEventArgs(new Point2D(workspace_vm.X, workspace_vm.Y)));
                workspace_vm.OnZoomChanged(this, new ZoomEventArgs(workspace_vm.Zoom));

                ToggleWorkspaceTabVisibility(WorkspaceTabs.SelectedIndex);
            }
        }

        private void TextBoxBase_OnTextChanged(object sender, TextChangedEventArgs e)
        {
            LogScroller.ScrollToBottom();
        }

        private void LoadPresetsMenus(object sender, RoutedEventArgs e)
        {
            //grab serialized presets from current workspace
            var PresetSet = dynamoViewModel.Model.CurrentWorkspace.Presets;
            // now grab all the states off the set and create a menu item for each one

            var statesMenu = (sender as MenuItem);
            var senderItems = statesMenu.Items.OfType<MenuItem>().Select(x => x.Tag).ToList();
            //only update the states menus if the states have been updated or the user
            // has switched workspace contexts, can check if stateItems List is different
            //from the presets on the current workspace
            if (!PresetSet.SequenceEqual(senderItems))
            {
                //dispose all state items in the menu
                statesMenu.Items.Clear();

                foreach (var state in PresetSet)
                {
                    //create a new menu item for each state in the options set
                    //when any of this buttons are clicked we'll call the SetWorkSpaceToStateCommand(state)
                    var stateItem = new MenuItem
                    {
                        Header = state.Name,
                        Tag = state
                    };
                    //the sender was the delete menu
                    stateItem.Click += DeleteState_Click;
                    stateItem.ToolTip = state.Description;
                    ((MenuItem)sender).Items.Add(stateItem);
                }
            }
        }

        private void DeleteState_Click(object sender, RoutedEventArgs e)
        {
            PresetModel state = (sender as MenuItem).Tag as PresetModel;
            var workspace = dynamoViewModel.CurrentSpace;
            workspace.HasUnsavedChanges = true;
            dynamoViewModel.Model.ExecuteCommand(new DynamoModel.DeleteModelCommand(state.GUID));
            //This is to remove the PATH (>) indicator from the preset submenu header
            //if there are no presets.
            dynamoViewModel.ShowNewPresetsDialogCommand.RaiseCanExecuteChanged();
        }

#if !__NO_SAMPLES_MENU
        /// <summary>
        ///     Setup the "Samples" sub-menu with contents of samples directory.
        /// </summary>
        private void LoadSamplesMenu()
        {
            var samplesDirectory = dynamoViewModel.Model.PathManager.SamplesDirectory;

            if (Directory.Exists(samplesDirectory))
            {
                var sampleFiles = new System.Collections.Generic.List<string>();
                string[] dirPaths = Directory.GetDirectories(samplesDirectory);
                string[] filePaths = Directory.GetFiles(samplesDirectory, "*.dyn");

                // handle top-level files
                if (filePaths.Length != 0)
                {
                    foreach (string path in filePaths)
                    {
                        var item = new MenuItem
                        {
                            Header = Path.GetFileNameWithoutExtension(path),
                            Tag = path
                        };
                        item.Click += OpenSample_Click;
                        SamplesMenu.Items.Add(item);
                        sampleFiles.Add(path);
                    }
                }

                // handle top-level dirs, TODO - factor out to a separate function, make recursive
                if (dirPaths.Any())
                {
                    foreach (string dirPath in dirPaths)
                    {
                        var dirItem = new MenuItem
                        {
                            Header = Path.GetFileName(dirPath),
                            Tag = Path.GetFileName(dirPath)
                        };

                        filePaths = Directory.GetFiles(dirPath, "*.dyn");
                        if (filePaths.Any())
                        {
                            foreach (string path in filePaths)
                            {
                                var item = new MenuItem
                                {
                                    Header = Path.GetFileNameWithoutExtension(path),
                                    Tag = path
                                };
                                item.Click += OpenSample_Click;
                                dirItem.Items.Add(item);
                                sampleFiles.Add(path);
                            }
                        }

                        // Skip folders with no sample graphs directly under them so the Samples
                        // menu does not show empty, unopenable submenus (DYN-10736).
                        if (dirItem.Items.Count > 0)
                        {
                            SamplesMenu.Items.Add(dirItem);
                        }
                    }
                }

                if (dirPaths.Any())
                {
                    var showInFolder = new MenuItem
                    {
                        Header = Wpf.Properties.Resources.DynamoViewHelpMenuShowInFolder,
                        Tag = dirPaths[0]
                    };
                    showInFolder.Click += OnShowInFolder;
                    SamplesMenu.Items.Add(new Separator());
                    SamplesMenu.Items.Add(showInFolder);
                }

                if (sampleFiles.Any() && startPage != null)
                {
                    var firstFilePath = Path.GetDirectoryName(sampleFiles.ToArray()[0]);
                    var rootPath = Path.GetDirectoryName(firstFilePath);
                    var root = new DirectoryInfo(rootPath);
                    var rootProperty = new SampleFileEntry("Samples", "Path");
                    startPage.WalkDirectoryTree(root, rootProperty);
                    startPage.SampleFiles.Add(rootProperty);
                }
            }
        }

        private static void OnShowInFolder(object sender, RoutedEventArgs e)
        {
            var folderPath = (string)((MenuItem)sender).Tag;
            Process.Start(new ProcessStartInfo("explorer.exe", "/select," + folderPath) { UseShellExecute = true });
        }
#endif

        private void OnDebugModesClick(object sender, RoutedEventArgs e)
        {
            var debugModesWindow = new DebugModesWindow();
            debugModesWindow.Owner = this;
            debugModesWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            debugModesWindow.ShowDialog();
        }

        private void OnPreferencesWindowClick(object sender, RoutedEventArgs e)
        {
            preferencesWindow = new PreferencesView(this);
            dynamoViewModel.OnPreferencesWindowChanged(preferencesWindow);
            preferencesWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            preferencesWindow.Show();
        }

        private void DynamoViewModelRequestShowPackageManager(object s, EventArgs e)
        {
            if (!DisplayTermsOfUseForAcceptance())
                return; // Terms of use not accepted.

            if (_pkgSearchVM == null)
            {
                _pkgSearchVM = new PackageManagerSearchViewModel(dynamoViewModel.PackageManagerClientViewModel);
            }

            if (_pkgVM == null)
            {
                _pkgVM = new PackageManagerViewModel(dynamoViewModel, _pkgSearchVM);
            }

            if (packageManagerWindow == null)
            {
                if (e is PackageManagerSizeEventArgs)
                {
                    var packageManagerSizeEventArgs = e as PackageManagerSizeEventArgs;
                    //Set a fixed size for the PackageManagerView
                    _pkgVM.Width = packageManagerSizeEventArgs.Width;
                    _pkgVM.Height = packageManagerSizeEventArgs.Height;
                }

                packageManagerWindow = new PackageManagerView(this, _pkgVM)
                {
                    Owner = this,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                };

                // setting the owner to the packageManagerWindow will centralize promts originating from the Package Manager
                dynamoViewModel.Owner = packageManagerWindow;

                packageManagerWindow.Closed += HandlePackageManagerWindowClosed;
                packageManagerWindow.Show();

                if (packageManagerWindow.IsLoaded && IsLoaded) packageManagerWindow.Owner = this;
            }

            packageManagerWindow.Focus();
            if (e is OpenPackageManagerEventArgs)
            {
                packageManagerWindow.Navigate((e as OpenPackageManagerEventArgs).Tab);
            }

            _pkgSearchVM.RefreshAndSearchAsync();
        }

        private void HandlePackageManagerWindowClosed(object sender, EventArgs e)
        {
            packageManagerWindow.Closed -= HandlePackageManagerWindowClosed;
            packageManagerWindow = null;
            // Reset owner back to the main Dynamo window so that dialogs opened after
            // the Package Manager closes do not attempt to use the now-closed window as owner.
            dynamoViewModel.Owner = this;

            var cmd = Analytics.TrackCommandEvent("PackageManager");
            cmd.Dispose();

            this.Activate();
        }

        /// <summary>
        /// Adds/Removes an overlay so the user won't be able to interact with the background (this behavior was implemented for Dynamo and for Library)
        /// </summary>
        /// <param name="isEnabled">True if the overlay is enable otherwise will be false</param>
        internal void EnableOverlayBlocker(bool isEnabled)
        {
            object[] parametersInvokeScript = new object[] { "fullOverlayVisible", new object[] { isEnabled } };
            ResourceUtilities.ExecuteJSFunction(this, parametersInvokeScript);
            var backgroundName = "BackgroundBlocker";

            if (isEnabled)
            {
                //By default the shortcutsBarGrid has a ZIndex = 1 then will be shown over the overlay that's why we need to change the ZIndex
                Panel.SetZIndex(shortcutsBarGrid, 0);
                var backgroundElement = new GuideBackground(this)
                {
                    Name = backgroundName,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Visibility = Visibility.Visible
                };

                //adds the overlay to the main Dynamo grid
                mainGrid.Children.Add(backgroundElement);
                Grid.SetColumnSpan(backgroundElement, mainGrid.ColumnDefinitions.Count);
                Grid.SetRowSpan(backgroundElement, mainGrid.RowDefinitions.Count);
            }
            else
            {
                //Restoring the ZIndex value to the default one.
                Panel.SetZIndex(shortcutsBarGrid, 1);
                var backgroundElement = mainGrid.Children.OfType<GuideBackground>().Where(element => element.Name == backgroundName).FirstOrDefault();
                if (backgroundElement != null)
                {
                    mainGrid.Children.Remove(backgroundElement);
                }
            }
        }

        /// <summary>
        /// Setup the "Samples" sub-menu with contents of samples directory.
        /// </summary>
        private void OpenSample_Click(object sender, RoutedEventArgs e)
        {
            var path = (string)((MenuItem)sender).Tag;

            var workspace = dynamoViewModel.HomeSpace;
            if (workspace.HasUnsavedChanges)
            {
                if (!dynamoViewModel.AskUserToSaveWorkspaceOrCancel(workspace))
                    return; // User has not saved his/her work.
            }

            dynamoViewModel.Model.CurrentWorkspace = dynamoViewModel.HomeSpace;
            dynamoViewModel.OpenCommand.Execute(path);
        }

        private void TabControlMenuItem_Click(object sender, RoutedEventArgs e)
        {
            BindingExpression be = ((MenuItem)sender).GetBindingExpression(HeaderedItemsControl.HeaderProperty);
            WorkspaceViewModel wsvm = (WorkspaceViewModel)be.DataItem;
            WorkspaceTabs.SelectedIndex = dynamoViewModel.Workspaces.IndexOf(wsvm);
            ToggleWorkspaceTabVisibility(WorkspaceTabs.SelectedIndex);
        }

        public CustomPopupPlacement[] PlacePopup(Size popupSize, Size targetSize, Point offset)
        {
            Point popupLocation = new Point(targetSize.Width - popupSize.Width, targetSize.Height);

            CustomPopupPlacement placement1 =
                new CustomPopupPlacement(popupLocation, PopupPrimaryAxis.Vertical);

            CustomPopupPlacement placement2 =
                new CustomPopupPlacement(popupLocation, PopupPrimaryAxis.Horizontal);

            CustomPopupPlacement[] ttplaces =
                new CustomPopupPlacement[] { placement1, placement2 };
            return ttplaces;
        }

        private void ToggleWorkspaceTabVisibility(int tabSelected)
        {
            // Switch off the start page first
            SlideWindowToIncludeTab(tabSelected);

            for (int tabIndex = 1; tabIndex < WorkspaceTabs.Items.Count; tabIndex++)
            {
                TabItem tabItem = (TabItem)WorkspaceTabs.ItemContainerGenerator.ContainerFromIndex(tabIndex);
                if (tabIndex < tabSlidingWindowStart || tabIndex > tabSlidingWindowEnd)
                    tabItem.Visibility = Visibility.Collapsed;
                else
                    tabItem.Visibility = Visibility.Visible;
            }
        }

        private int GetSlidingWindowSize()
        {
            int tabCount = WorkspaceTabs.Items.Count;

            // Note: returning -1 for Home tab being always visible.
            // Home tab is not taken account into sliding window
            if (tabCount > Configurations.MinTabsBeforeClipping)
            {
                // Usable tab control width need to exclude tabcontrol menu
                int usableTabControlWidth = (int)WorkspaceTabs.ActualWidth - Configurations.TabControlMenuWidth;

                int fullWidthTabsVisible = usableTabControlWidth / Configurations.TabDefaultWidth;

                if (fullWidthTabsVisible < Configurations.MinTabsBeforeClipping)
                    return Configurations.MinTabsBeforeClipping - 1;
                else
                {
                    if (tabCount < fullWidthTabsVisible)
                        return tabCount - 1;

                    return fullWidthTabsVisible - 1;
                }
            }
            else
                return tabCount - 1;
        }

        private void SlideWindowToIncludeTab(int tabSelected)
        {
            int newSlidingWindowSize = GetSlidingWindowSize();

            if (newSlidingWindowSize == 0)
            {
                tabSlidingWindowStart = tabSlidingWindowEnd = 0;
                return;
            }

            if (tabSelected != 0)
            {
                // Selection is not home tab
                if (tabSelected < tabSlidingWindowStart)
                {
                    // Slide window towards the front
                    tabSlidingWindowStart = tabSelected;
                    tabSlidingWindowEnd = tabSlidingWindowStart + (newSlidingWindowSize - 1);
                }
                else if (tabSelected > tabSlidingWindowEnd)
                {
                    // Slide window towards the end
                    tabSlidingWindowEnd = tabSelected;
                    tabSlidingWindowStart = tabSlidingWindowEnd - (newSlidingWindowSize - 1);
                }
                else
                {
                    int currentSlidingWindowSize = tabSlidingWindowEnd - tabSlidingWindowStart + 1;
                    int windowDiff = Math.Abs(currentSlidingWindowSize - newSlidingWindowSize);

                    // Handles sliding window size change caused by window resizing
                    if (currentSlidingWindowSize > newSlidingWindowSize)
                    {
                        // Trim window
                        while (windowDiff > 0)
                        {
                            if (tabSelected == tabSlidingWindowEnd)
                                tabSlidingWindowStart++; // Trim from front
                            else
                                tabSlidingWindowEnd--; // Trim from end

                            windowDiff--;
                        }
                    }
                    else if (currentSlidingWindowSize < newSlidingWindowSize)
                    {
                        // Expand window
                        int lastTab = WorkspaceTabs.Items.Count - 1;

                        while (windowDiff > 0)
                        {
                            if (tabSlidingWindowEnd == lastTab)
                                tabSlidingWindowStart--;
                            else
                                tabSlidingWindowEnd++;

                            windowDiff--;
                        }
                    }
                    else
                    {
                        // Handle tab closing

                    }
                }
            }
            else
            {
                // Selection is home tab
                int currentSlidingWindowSize = tabSlidingWindowEnd - tabSlidingWindowStart + 1;
                int windowDiff = Math.Abs(currentSlidingWindowSize - newSlidingWindowSize);

                int lastTab = WorkspaceTabs.Items.Count - 1;

                // Handles sliding window size change caused by window resizing and tab close
                if (currentSlidingWindowSize > newSlidingWindowSize)
                {
                    // Trim window
                    while (windowDiff > 0)
                    {
                        tabSlidingWindowEnd--; // Trim from end

                        windowDiff--;
                    }
                }
                else if (currentSlidingWindowSize < newSlidingWindowSize)
                {
                    // Expand window due to window resize
                    while (windowDiff > 0)
                    {
                        if (tabSlidingWindowEnd == lastTab)
                            tabSlidingWindowStart--;
                        else
                            tabSlidingWindowEnd++;

                        windowDiff--;
                    }
                }
                else
                {
                    // Handle tab closing with no change in window size
                    // Shift window
                    if (tabSlidingWindowEnd > lastTab)
                    {
                        tabSlidingWindowStart--;
                        tabSlidingWindowEnd--;
                    }
                    // Handle case that selected tab is still 0 and 
                    // a new tab is created. 
                    else if (tabSlidingWindowEnd < lastTab)
                    {
                        tabSlidingWindowEnd++;
                    }
                }
            }
        }

        private void LibraryHandle_MouseEnter(object sender, MouseEventArgs e)
        {
            Grid g = (Grid)sender;
            StackPanel sp = (StackPanel)(g.Children[0]);
            TextBlock tb = (TextBlock)(sp.Children[0]);
            Image collapseIcon = (Image)sp.Children[1];

            UpdateHandleHoveredStyle(tb, collapseIcon);
        }

        private void UpdateHandleHoveredStyle(TextBlock text, Image icon)
        {
            var bc = new BrushConverter();
            text.Foreground = (Brush)bc.ConvertFrom("#cccccc");

            if (LibraryCollapsed || ExtensionsCollapsed)
            {
                Uri imageUri;
                imageUri = new Uri(@"pack://application:,,,/DynamoCoreWpf;component/UI/Images/expand_hover.png");
                BitmapImage hover = new BitmapImage(imageUri);
                icon.Source = hover;
            }
        }

        private void ExtensionHandle_MouseEnter(object sender, MouseEventArgs e)
        {
            Grid g = (Grid)sender;
            StackPanel sp = (StackPanel)(g.Children[0]);
            TextBlock tb = (TextBlock)(sp.Children[1]);
            Image collapseIcon = (Image)sp.Children[0];

            UpdateHandleHoveredStyle(tb, collapseIcon);
        }

        private void OnlineStatusGrid_MouseEnter(object sender, MouseEventArgs e)
        {
            // Trigger connectivity check when hovering over network status indicator
            if (dynamoViewModel != null)
            {
                dynamoViewModel.CheckOnlineAccess();
            }
        }

        private bool libraryCollapsed;
        private bool extensionsCollapsed;
        private GridLength? extensionsColumnWidth;

        // Default side bar width
        private const int defaultSideBarWidth = 200;
        //By default the extension bar width in px;
        private const int defaultRightSideBarWidth = 455;
        // By default the extension bar over canvas size ratio is 2/5
        private const int DefaultExtensionBarWidthMultiplier = 2;

        /// <summary>
        /// Check if library is collapsed or expanded
        /// </summary>
        public bool LibraryCollapsed
        {
            get
            {
                // Threshold that determines if button should be displayed
                if (LeftExtensionsViewColumn.Width.Value < SideBarCollapseThreshold)
                { libraryCollapsed = true; }

                else
                { libraryCollapsed = false; }

                return libraryCollapsed;
            }
        }

        /// <summary>
        /// Check if extensions right side bar is collapsed or expanded
        /// </summary>
        public bool ExtensionsCollapsed
        {
            get
            {
                if (CanvasColumn.Width.Value == 5)
                {
                    extensionsCollapsed = RightExtensionsViewColumn.Width.Value == 0;
                }
                else
                {
                    extensionsCollapsed = RightExtensionsViewColumn.ActualWidth < RightSideBarCollapseThreshold;
                }
                return extensionsCollapsed;
            }
        }

        /// <summary>
        /// A bool controlling the appearance of the Dynamo home navigation page
        /// TODO: remove this public property and archive the feature flag in Dynamo 4.0
        /// </summary>
        public bool IsNewAppHomeEnabled
        {
            get
            {
                return true;
            }
        }

        // Check if library is collapsed or expanded and apply appropriate button state
        private void UpdateLibraryCollapseIcon()
        {
            if (LibraryCollapsed)
            {
                collapsedLibrarySidebar.Visibility = Visibility.Visible;
            }
            else
            {
                collapsedLibrarySidebar.Visibility = Visibility.Collapsed;
            }

        }

        // Show the extensions right side bar when there is atleast one extension
        private void HideOrShowRightSideBar(NotifyCollectionChangedAction action = NotifyCollectionChangedAction.Reset)
        {
            if (dynamoViewModel.SideBarTabItems.Count == 0)
            {
                if (RightExtensionsViewColumn.Width.Value != 0
                    && RightExtensionsViewColumn.ActualWidth > RightSideBarCollapseThreshold)
                {
                    extensionsColumnWidth = RightExtensionsViewColumn.Width;
                }
                RightExtensionsViewColumn.Width = new GridLength(0, GridUnitType.Star);
                collapsedExtensionSidebar.Visibility = Visibility.Collapsed;
            }
            else
            {
                if (action.Equals(NotifyCollectionChangedAction.Add))
                {
                    if (ExtensionsCollapsed)
                    {
                        ExpandRightExtensionView(true);
                    }
                    collapsedExtensionSidebar.Visibility = Visibility.Visible;
                }
            }
        }

        private void OnCollapsedLeftSidebarClick(object sender, EventArgs e)
        {
            ToggleLibrarySidebarCollapseStatus();
        }

        /// <summary>
        /// Made internal for testing purposes only.
        /// </summary>
        internal void ToggleLibrarySidebarCollapseStatus()
        {
            if (LibraryCollapsed)
            {
                // Restore extension view to default width (200)
                LeftExtensionsViewColumn.Width = new GridLength(defaultSideBarWidth, GridUnitType.Star);
            }
            else
            {
                LeftExtensionsViewColumn.Width = new GridLength(0, GridUnitType.Star);
            }

            UpdateLibraryCollapseIcon();
        }

        private void OnCollapsedRightSidebarClick(object sender, EventArgs e)
        {
            ToggleExtensionBarCollapseStatus();
        }

        /// <summary>
        /// Made internal for testing purposes only.
        /// </summary>
        internal void ToggleExtensionBarCollapseStatus()
        {
            if (ExtensionsCollapsed)
            {
                ExpandRightExtensionView();
            }
            else
            {
                extensionsColumnWidth = RightExtensionsViewColumn.Width;
                RightExtensionsViewColumn.Width = new GridLength(0, GridUnitType.Star);
            }
            // TODO: Maynot need this depending on tab design
            UpdateLibraryCollapseIcon();
        }
        /// <summary>
        /// To set the widht of the Right Extension side bar to the default value or to the last value before it was collapsed based on the current width of the extension bar.
        /// The forceDefaultWidth parameter is used when the extension bar is being collapsed/resized beyond the threshold, in that case we want to reset the width of the extension bar to the default value instead of the last value before it was collapsed.
        /// </summary>
        /// <param name="forceDefaultWidth">true - to set the width to the default width value</param>
        private void ExpandRightExtensionView(bool forceDefaultWidth = false)
        {
            if (extensionsColumnWidth == null)
            {
                RightExtensionsViewColumn.Width = new GridLength(DefaultExtensionBarWidthMultiplier, GridUnitType.Star);
            }
            else if (!extensionsColumnWidth.Value.Value.Equals(DefaultExtensionBarWidthMultiplier))
            {
                if (extensionsColumnWidth.Value.Value <= RightSideBarCollapseThreshold || forceDefaultWidth)
                {
                    RightExtensionsViewColumn.Width = new GridLength(defaultRightSideBarWidth, GridUnitType.Star);
                }
                else
                {
                    RightExtensionsViewColumn.Width = new GridLength(extensionsColumnWidth.Value.Value, GridUnitType.Star);
                }
            }
            else
            {
                RightExtensionsViewColumn.Width = new GridLength(extensionsColumnWidth.Value.Value, GridUnitType.Star);
            }
        }

        private void LibraryHandle_MouseLeave(object sender, MouseEventArgs e)
        {
            Grid g = (Grid)sender;
            StackPanel sp = (StackPanel)(g.Children[0]);
            TextBlock tb = (TextBlock)(sp.Children[0]);
            Image collapseIcon = (Image)sp.Children[1];

            UpdateHandleUnhoveredStyle(tb, collapseIcon);
            UpdateLibraryCollapseIcon();
        }

        private void UpdateHandleUnhoveredStyle(TextBlock text, Image icon)
        {
            var bc = new BrushConverter();
            text.Foreground = (Brush)bc.ConvertFromString("#aaaaaa");

            Uri imageUri;
            imageUri = new Uri(@"pack://application:,,,/DynamoCoreWpf;component/UI/Images/expand_normal.png");
            BitmapImage hover = new BitmapImage(imageUri);
            icon.Source = hover;
        }

        private void ExtensionHandle_MouseLeave(object sender, MouseEventArgs e)
        {
            Grid g = (Grid)sender;
            StackPanel sp = (StackPanel)(g.Children[0]);
            TextBlock tb = (TextBlock)(sp.Children[1]);
            Image collapseIcon = (Image)sp.Children[0];

            UpdateHandleUnhoveredStyle(tb, collapseIcon);
        }

        private void LibraryClicked(object sender, EventArgs e)
        {
            restoreWidth = sidebarGrid.ActualWidth;
            LeftExtensionsViewColumn.MinWidth = 0;

            mainGrid.ColumnDefinitions[0].Width = new GridLength(0.0);
            verticalSplitter.Visibility = Visibility.Collapsed;
            sidebarGrid.Visibility = Visibility.Collapsed;

            horizontalSplitter.Width = double.NaN;
            UserControl view = (UserControl)sidebarGrid.Children[0];
            view.Visibility = Visibility.Collapsed;

            sidebarGrid.Visibility = Visibility.Collapsed;
            collapsedLibrarySidebar.Visibility = Visibility.Visible;
        }

        private void ExtensionsButtonClicked(object sender, EventArgs e)
        {
            restoreWidth = sidebarExtensionsGrid.ActualWidth;
            RightExtensionsViewColumn.MinWidth = 0;

            mainGrid.ColumnDefinitions[0].Width = new GridLength(0.0);
            extensionSplitter.Visibility = Visibility.Collapsed;
            sidebarExtensionsGrid.Visibility = Visibility.Collapsed;

            horizontalSplitter.Width = double.NaN;
            UserControl view = (UserControl)sidebarExtensionsGrid.Children[0];
            view.Visibility = Visibility.Collapsed;

            sidebarExtensionsGrid.Visibility = Visibility.Collapsed;
            collapsedExtensionSidebar.Visibility = Visibility.Visible;
        }

        private void Workspace_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            //http://stackoverflow.com/questions/4474670/how-to-catch-the-ending-resize-window

            // Children of the workspace, including the zoom border and the endless grid
            // are expensive to resize. We use a timer here to defer resizing until 
            // after workspace resizing is complete. This improves the responziveness of
            // the UI during resize.

            _workspaceResizeTimer.IsEnabled = true;
            _workspaceResizeTimer.Stop();
            _workspaceResizeTimer.Start();
        }

        private void _resizeTimer_Tick(object sender, EventArgs e)
        {
            _workspaceResizeTimer.IsEnabled = false;

            // end of timer processing
            if (dynamoViewModel == null)
                return;
            dynamoViewModel.WorkspaceActualSize(border.ActualWidth, border.ActualHeight);
        }

        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            Analytics.TrackActivityStatus(HeartBeatType.User.ToString());
            dynamoViewModel.IsMouseDown = true;
        }

        private void Window_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            dynamoViewModel.IsMouseDown = false;
        }

        private void WorkspaceTabs_TargetUpdated(object sender, DataTransferEventArgs e)
        {
            if (WorkspaceTabs.SelectedIndex >= 0)
                ToggleWorkspaceTabVisibility(WorkspaceTabs.SelectedIndex);
            UpdateWorkspaceTabSizes();
        }

        private void WorkspaceTabs_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ToggleWorkspaceTabVisibility(WorkspaceTabs.SelectedIndex);

            UpdateWorkspaceTabSizes();

            // When workspace is resized apply appropriate library expand/collapse icon
            UpdateLibraryCollapseIcon();
        }

        // The Workspace TabItems must appear to the right of icon buttons (New File, Open, Save, Undo, Redo)
        // but never overlap them. 230 is the minimum offset required to achieve this. 
        // If the library panel is stretched greater than 230, they must align with its width instead.
        private const int FirstTabItemMinimumLeftMarginOffset = 230;
        private const int LibraryScrollBarWidth = 15;

        /// <summary>
        /// Updates the workspace TabItems to have the correct margins in response to events
        /// such as the library being stretched or a Custom Node workspace being created.
        /// </summary>
        private void UpdateWorkspaceTabSizes()
        {

            // We measure the full library width at runtime.
            int fullLibraryWidth = dynamoViewModel.LibraryWidth + LibraryScrollBarWidth;

            // Difference between the full library width (at runtime) and the minimum offset required
            // by the TabItems to not overlap the 5 icon buttons.
            int difference = fullLibraryWidth - FirstTabItemMinimumLeftMarginOffset;

            // If the library is narrower than the minimum width, we set the TabItems' left margin
            // to be the minimum offset required to not overlap the 5 icon buttons. 
            // If it's equal to or greater, we set the TabItems' left margin to be the difference
            // i.e. to align with the library panel.
            int leftMargin = fullLibraryWidth < FirstTabItemMinimumLeftMarginOffset ? difference : 0;

            List<TabItem> tabItems = WpfUtilities.ChildrenOfType<TabItem>(WorkspaceTabs).ToList();
            if (tabItems.Count < 1) return;

            // We iterate through each TabItem in the WorkspaceTabs TabControl and set its left and 
            // right margins, thereby offsetting the TabItem horizontally from the left edge
            // of the TabControl (AKA the left edge of the workspace).
            foreach (TabItem tabItem in tabItems)
            {
                tabItem.Margin = new System.Windows.Thickness(-leftMargin, 0, leftMargin, 0);
            }

            PinHomeButton();
        }

        private void DynamoView_OnDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                Activate();
                // Note that you can have more than one file.
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);

                if (dynamoViewModel.HomeSpace.HasUnsavedChanges && !dynamoViewModel.AskUserToSaveWorkspaceOrCancel(dynamoViewModel.HomeSpace))
                {
                    return;
                }

                if (dynamoViewModel.OpenCommand.CanExecute(files[0]))
                {
                    dynamoViewModel.OpenCommand.Execute(files[0]);
                }

            }

            e.Handled = true;
        }


        private void Log(ILogMessage obj)
        {
            dynamoViewModel.Model.Logger.Log(obj);
        }

        private void Log(string message)
        {
            Log(LogMessage.Info(message));
        }
        private void LogNotification(NotificationMessage notification)
        {
            dynamoViewModel.Model.Logger.LogNotification(notification.Sender, notification.Title, notification.ShortMessage, notification.DetailedMessage);
        }

        private void Window_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            //if original sender was scroll bar(i.e Thumb) don't close the popup.
            if (!(e.OriginalSource is Thumb) && !(e.OriginalSource is TextBox))
            {
                HidePopupWhenWindowDeactivated(sender);
            }
        }

        private void GetStartedMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ShowGetStartedGuidedTour();
        }


        private void HomeButton_Click(object sender, RoutedEventArgs e)
        {
            if (!this.dynamoViewModel.ShowStartPage)
            {
                this.dynamoViewModel.ShowStartPage = true;
            }
        }

        /// <summary>
        /// This method probably will be modified or deleted in the future when the GuideManager and Guide class are created
        /// For now will be used just for testing/demo purposes since the popups will be created probably in the Guide class.
        /// </summary>
        private void ShowGetStartedGuidedTour()
        {
            //We pass the root UIElement to the GuidesManager so we can found other child UIElements
            try
            {
                dynamoViewModel.MainGuideManager.LaunchTour(GuidesManager.GetStartedGuideName);
            }
            catch (Exception)
            {
                sidebarGrid.Visibility = Visibility.Visible;
            }
        }

        private void RightExtensionSidebar_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            //This line will make the width of the right extension bar to be proportional.
            RightExtensionsViewColumn.Width = new GridLength(RightExtensionsViewColumn.ActualWidth, GridUnitType.Star);
            //Setting the width of right extension after resize to only if extension bar width is greater than threshold value.
            if (RightExtensionsViewColumn.ActualWidth > RightSideBarCollapseThreshold)
            {
                extensionsColumnWidth = RightExtensionsViewColumn.Width;
            }
        }

        private void PackagesMenuGuide_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                dynamoViewModel.MainGuideManager.LaunchTour(GuidesManager.PackagesGuideName);
            }
            catch (Exception)
            {
                sidebarGrid.Visibility = Visibility.Visible;
            }
        }

        private void FileTrustWarning_Click(object sender, RoutedEventArgs e)
        {
            var dynViewModel = DataContext as DynamoViewModel;
            if (dynViewModel.FileTrustViewModel == null) return;
            dynViewModel.FileTrustViewModel.ShowWarningPopup = true;
        }

        private void DynamoView_Activated(object sender, EventArgs e)
        {
            if (fileTrustWarningPopup != null && dynamoViewModel.ViewingHomespace)
            {
                fileTrustWarningPopup.ManagePopupActivation(true);
            }
        }

        private void DynamoView_Deactivated(object sender, EventArgs e)
        {
            if (fileTrustWarningPopup != null)
                fileTrustWarningPopup.ManagePopupActivation(false);
        }

        private void TabItem_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (this.dynamoViewModel.ShowStartPage)
                this.dynamoViewModel.ShowStartPage = false;
        }

        private void PinHomeButton()
        {
            const int minimumLeftMarginOffset = FirstTabItemMinimumLeftMarginOffset - LibraryScrollBarWidth;

            var parentGrid = (Grid)verticalSplitter.Parent;
            var columnWidth = parentGrid.ColumnDefinitions[0].ActualWidth == 0
                ? dynamoViewModel.LibraryWidth + LibraryScrollBarWidth
                : parentGrid.ColumnDefinitions[0].ActualWidth;

            // Constrain the position of the HomeButton.
            if (columnWidth < minimumLeftMarginOffset)
            {
                this.dynamoViewModel.MinLeftMarginOffset = minimumLeftMarginOffset - columnWidth;
            }
            else
            {
                this.dynamoViewModel.MinLeftMarginOffset = 0;
            }
        }

        public void Dispose()
        {
            viewExtensionManager.Dispose();
            if (dynamoViewModel.Model.AuthenticationManager.HasAuthProvider && loginService != null)
            {
                dynamoViewModel.Model.AuthenticationManager.AuthProvider.RequestLogin -= loginService.ShowLogin;
            }

            // Removing the tab items list handler
            dynamoViewModel.SideBarTabItems.CollectionChanged -= this.OnCollectionChanged;
            shortcutBar?.Dispose();

            if (fileTrustWarningPopup != null)
            {
                fileTrustWarningPopup.CleanPopup();
            }
            //TODO code smell.
            var workspaceView = this.ChildOfType<WorkspaceView>();
            workspaceView?.Dispose();
        }

        internal bool DisableExtensionWhenNoNetworkMode(string extensionId, string extensionName, string action)
        {
            if (dynamoViewModel.Model.NoNetworkMode &&
                (string.Equals(extensionId, AutodeskAssistantExtensionId, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(extensionId, McpViewExtensionId, StringComparison.OrdinalIgnoreCase)))
            {
                Log($"Package/Extension {extensionName} not {action} because NoNetworkMode flag is active");

                return true;
            }

            return false;
        }

        /// <summary>
        /// Prevents the Autodesk Assistant and MCP View extensions from being (re-)opened when
        /// Autodesk Identity (IDSDK) is not initialized, so the native "Create Assistant" call chain
        /// that requires Identity never fires and cannot cascade into a series of error dialogs.
        /// Loaded() itself still runs regardless, so the extension can register its own UI.
        /// </summary>
        internal bool DisableExtensionWhenIDSDKNotInitialized(string extensionId, string extensionName, string action)
        {
            if ((string.Equals(extensionId, AutodeskAssistantExtensionId, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(extensionId, McpViewExtensionId, StringComparison.OrdinalIgnoreCase)) &&
                !dynamoViewModel.IsIDSDKInitialized(showWarning: false))
            {
                Log($"Package/Extension {extensionName} not {action} because Autodesk Identity (IDSDK) is not initialized");

                return true;
            }

            return false;
        }

        /// <summary>
        /// Prevents the Autodesk Assistant and MCP View extensions from being (re-)opened when
        /// Autodesk Identity (IDSDK) in this process cannot validate MCP bearer tokens, so the user
        /// is not led into a panel where every MCP tool call is rejected with HTTP 401 (DYN-10773).
        /// <para>
        /// Deliberately shaped like <see cref="DisableExtensionWhenIDSDKNotInitialized"/> rather than
        /// <see cref="DisableExtensionWhenNoNetworkMode"/>: <c>Startup()</c> and <c>Loaded()</c> still
        /// run, so an extension keeps whatever UI it registers and can present its own disabled state.
        /// Only opening the panel — and the automatic re-open of a previously-open one — is blocked.
        /// </para>
        /// <para>
        /// Blocks only on a definitive <see cref="McpTokenValidationAvailability.Unavailable"/>.
        /// <see cref="McpTokenValidationAvailability.Unknown"/> — IDSDK not mapped into the process,
        /// so nothing can be concluded — deliberately fails open.
        /// </para>
        /// <para>
        /// Two distinct causes reach the blocking branch, and they are logged differently
        /// (DYN-10778): an IDSDK that does not export the MCP validation entry point, and an ADP
        /// Desktop SDK that is not installed at all, so <c>AdpSDKIdentityWrapper.dll</c> — the
        /// library DynamoMCP actually P/Invokes — never resolves. The second is invisible to the
        /// export probe, because IDSDK itself is healthy in that case.
        /// </para>
        /// </summary>
        /// <param name="extensionId">Unique id of the extension being considered.</param>
        /// <param name="extensionName">Display name, used only for the log line.</param>
        /// <returns>True when the extension's panel must not be opened.</returns>
        internal bool DisableExtensionWhenMcpTokenValidationUnavailable(string extensionId, string extensionName)
        {
            if (!string.Equals(extensionId, AutodeskAssistantExtensionId, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(extensionId, McpViewExtensionId, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Read the verdict and its cause in one evaluation. Asking for them separately would
            // run two probes, and the states that matter here are deliberately not cached, so the
            // second could disagree with the first — logging a cause that no longer applies, or
            // withholding an extension on a verdict a re-check would have failed open on.
            var (availability, reason) = IdsdkMcpTokenValidation.GetStatus();

            if (availability == McpTokenValidationAvailability.Unavailable)
            {
                // The two causes need different guidance: one is an out-of-date Identity Manager,
                // the other a missing ADP Desktop SDK install. Reporting the export message for a
                // wrapper that is not on disk at all would send the reader after the wrong thing.
                Log(reason == McpTokenValidationUnavailableReason.AdpWrapperMissing
                    ? string.Format(
                        CultureInfo.CurrentCulture,
                        Res.ExtensionNotOfferedAdpWrapperMissing,
                        extensionName,
                        IdsdkMcpTokenValidation.AdpWrapperModuleName)
                    : string.Format(
                        CultureInfo.CurrentCulture,
                        Res.ExtensionNotOfferedMcpTokenValidationUnavailable,
                        extensionName,
                        IdsdkMcpTokenValidation.IdsdkModuleName,
                        IdsdkMcpTokenValidation.McpValidateTokenExport));

                return true;
            }

            return false;
        }
    }
}
