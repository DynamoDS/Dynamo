using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Dynamo.Controls;
using Dynamo.Graph;
using Dynamo.Graph.Annotations;
using Dynamo.Graph.Nodes;
using Dynamo.Graph.Notes;
using Dynamo.Graph.Workspaces;
using Dynamo.Models;
using Dynamo.PythonServices;
using Dynamo.Search.SearchElements;
using Dynamo.Selection;
using Dynamo.UI;
using Dynamo.UI.Controls;
using Dynamo.Utilities;
using Dynamo.ViewModels;
using Dynamo.Wpf.UI;
using Dynamo.Wpf.Utilities;
using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace Dynamo.Views
{
    /// <summary>
    /// Interaction logic for WorkspaceView.xaml
    /// </summary>
    public partial class WorkspaceView: IDisposable
    {
        public enum CursorState
        {
            ArcAdding,
            ArcRemoving,
            ArcSelecting,
            NodeCondensation,
            NodeExpansion,
            LibraryClick,
            Drag,
            Move,
            Pan,
            ActivePan,
            UsualPointer,
            RectangularSelection,
            ResizeDiagonal,
            ResizeVertical,
            ResizeHorizontal
        }

        private DragCanvas workBench;
        private readonly DataTemplate draggedSelectionTemplate;
        private DraggedAdorner draggedAdorner;
        private object draggedData;
        private Point startMousePosition;
        private Point initialMousePosition;
        private PortViewModel snappedPort;
        private double currentNodeCascadeOffset;
        private Point inCanvasSearchPosition;
        private Window ownerWindow;

        static internal event Action<Window, ViewModelBase> RequestShowNodeAutoCompleteBar;
        private double currentRenderScale = -1;
        internal const double MaxExportDimension = 16384;

        // The end dots are 11px with a -5px margin, so they reach up to 6px past the curve ends.
        private const double ConnectorCurveBoundsPadding = 6;

        public WorkspaceViewModel ViewModel
        {
            get
            {
                return DataContext as WorkspaceViewModel;
            }
        }

        /// <summary>
        /// Gets the outer canvas used for overlay elements like context menus and tooltips.
        /// This canvas is not affected by zoom or pan, so it can be used to place UI elements
        /// at a fixed screen size regardless of workspace scaling.
        /// </summary>
        public Grid OuterCanvas => outerCanvas;

        internal bool IsSnappedToPort
        {
            get
            {
                return snappedPort != null;
            }
        }

        internal GeometryScalingPopup GeoScalingPopup { get; set; }

        /// <summary>
        /// Constructor
        /// </summary>
        public WorkspaceView()
        {
            Resources.MergedDictionaries.Add(SharedDictionaryManager.DynamoModernDictionary);
            Resources.MergedDictionaries.Add(SharedDictionaryManager.DynamoColorsAndBrushesDictionary);
            Resources.MergedDictionaries.Add(SharedDictionaryManager.DataTemplatesDictionary);
            Resources.MergedDictionaries.Add(SharedDictionaryManager.DynamoConvertersDictionary);
            Resources.MergedDictionaries.Add(SharedDictionaryManager.ConnectorsDictionary);

            InitializeComponent();

            DataContextChanged += OnWorkspaceViewDataContextChanged;
            Loaded += WorkspaceView_Loaded;
            Unloaded += WorkspaceView_Unloaded;

            // The AI-touched glow clock starts when a node comes on screen
            zoomBorder.ViewSettingsChanged += ZoomBorder_ViewSettingsChanged;
            outerCanvas.SizeChanged += OuterCanvas_SizeChanged;
            IsVisibleChanged += WorkspaceView_IsVisibleChanged;

            // view of items to drag
            draggedSelectionTemplate = (DataTemplate)FindResource("DraggedSelectionTemplate");
            var dictionaries = draggedSelectionTemplate.Resources.MergedDictionaries;

            // let draggedSelectionTemplate know about views of node, note, annotation, connector
            dictionaries.Add(SharedDictionaryManager.ConnectorsDictionary);
            dictionaries.Add(SharedDictionaryManager.DataTemplatesDictionary);
        }

        void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case "CurrentSpace":
                case "ShowStartPage":
                    // When workspace is changed(e.g. from home to custom) 
                    // or when go to start page, close InCanvasSearch and ContextMenu.
                    ShowHideInCanvasControl(ShowHideFlags.Hide);
                    ShowHideContextMenu(ShowHideFlags.Hide);

                    // Back from the Home page: glows that waited behind it can start now
                    if (e.PropertyName == "ShowStartPage" && ViewModel?.DynamoViewModel?.ShowStartPage == false)
                    {
                        RequestAIHaloVisibilityCheck();
                    }
                    break;
            }
        }

        /// <summary>
        /// clean up view model subscriptions to prevent memory leak
        /// </summary>
        /// <param name="ViewModel"></param>
        private void RemoveViewModelsubscriptions(WorkspaceViewModel ViewModel)
        {
            ViewModel.RequestShowInCanvasSearch -= ShowHideInCanvasControl;
            ViewModel.RequestHideAllPopup -= HideAllPopUp;
            ViewModel.RequestNodeAutoCompleteSearch -= ShowNodeAutoCompleteControl;
            ViewModel.RequestNodeAutoCompleteBar -= ShowNodeAutoCompleteBar;
            ViewModel.RequestPortContextMenu -= ShowHidePortContextMenu;
            ViewModel.DynamoViewModel.PropertyChanged -= ViewModel_PropertyChanged;

            ViewModel.ZoomChanged -= vm_ZoomChanged;
            ViewModel.RequestZoomToViewportCenter -= vm_ZoomAtViewportCenter;
            ViewModel.RequestZoomToViewportPoint -= vm_ZoomAtViewportPoint;
            ViewModel.RequestZoomToFitView -= vm_ZoomToFitView;
            ViewModel.RequestCenterViewOnStepNode -= CenterViewOnStepNode;
            ViewModel.RequestCenterViewOnElement -= CenterViewOnElement;

            ViewModel.RequestAddViewToOuterCanvas -= vm_RequestAddViewToOuterCanvas;
            ViewModel.WorkspacePropertyEditRequested -= VmOnWorkspacePropertyEditRequested;
            ViewModel.RequestSelectionBoxUpdate -= VmOnRequestSelectionBoxUpdate;
            ViewModel.UnpinAllPreviewBubblesTriggered -= vm_UnpinAllPreviewBubblesTriggered;

            ViewModel.Model.RequestNodeCentered -= vm_RequestNodeCentered;
            ViewModel.Model.CurrentOffsetChanged -= vm_CurrentOffsetChanged;
            ViewModel.AIHaloGlowWaiting -= RequestAIHaloVisibilityCheck;
            DynamoSelection.Instance.Selection.CollectionChanged -= OnSelectionCollectionChanged;
            infiniteGridView.DetachFromZoomBorder(zoomBorder);

            currentRenderScale = -1;
        }

        /// <summary>
        /// Attach view model subscriptions
        /// </summary>
        /// <param name="ViewModel"></param>
        private void AttachViewModelsubscriptions(WorkspaceViewModel ViewModel)
        {
            ViewModel.RequestShowInCanvasSearch += ShowHideInCanvasControl;
            ViewModel.RequestHideAllPopup += HideAllPopUp;
            ViewModel.RequestNodeAutoCompleteSearch += ShowNodeAutoCompleteControl;
            ViewModel.RequestNodeAutoCompleteBar += ShowNodeAutoCompleteBar;
            ViewModel.RequestPortContextMenu += ShowHidePortContextMenu;
            ViewModel.DynamoViewModel.PropertyChanged += ViewModel_PropertyChanged;

            ViewModel.ZoomChanged += vm_ZoomChanged;
            ViewModel.RequestZoomToViewportCenter += vm_ZoomAtViewportCenter;
            ViewModel.RequestZoomToViewportPoint += vm_ZoomAtViewportPoint;
            ViewModel.RequestZoomToFitView += vm_ZoomToFitView;
            ViewModel.RequestCenterViewOnStepNode += CenterViewOnStepNode;
            ViewModel.RequestCenterViewOnElement += CenterViewOnElement;

            ViewModel.RequestAddViewToOuterCanvas += vm_RequestAddViewToOuterCanvas;
            ViewModel.WorkspacePropertyEditRequested += VmOnWorkspacePropertyEditRequested;
            ViewModel.RequestSelectionBoxUpdate += VmOnRequestSelectionBoxUpdate;
            ViewModel.UnpinAllPreviewBubblesTriggered += vm_UnpinAllPreviewBubblesTriggered;

            ViewModel.Model.RequestNodeCentered += vm_RequestNodeCentered;
            ViewModel.Model.CurrentOffsetChanged += vm_CurrentOffsetChanged;
            ViewModel.AIHaloGlowWaiting += RequestAIHaloVisibilityCheck;
            DynamoSelection.Instance.Selection.CollectionChanged += OnSelectionCollectionChanged;
            infiniteGridView.AttachToZoomBorder(zoomBorder);

            // A workspace shown in this view (for example after switching tabs) may have glows waiting
            RequestAIHaloVisibilityCheck();
        }

        private void ShowNodeAutoCompleteControl()
        {            
            if (ViewModel.NodeAutoCompleteSearchViewModel.PortViewModel == null) return;
            // if the MLRecommendation is default but user not accepting TOU, display notification
            if (ViewModel.NodeAutoCompleteSearchViewModel.IsDisplayingMLRecommendation && !ViewModel.NodeAutoCompleteSearchViewModel.IsMLAutocompleteTOUApproved)
            {
                ViewModel.DynamoViewModel.ToastManager.CreateRealTimeInfoWindow(Wpf.Properties.Resources.NotificationToAgreeMLNodeautocompleteTOU, true);
                return;
            }

            NodeAutoCompleteSearchControl.PrepareAndShowNodeAutoCompleteSearch(Window.GetWindow(this), ViewModel.NodeAutoCompleteSearchViewModel);
        }

        private void ShowNodeAutoCompleteBar(PortViewModel viewModel)
        {
            RequestShowNodeAutoCompleteBar?.Invoke(Window.GetWindow(this), viewModel);
        }

        private void ShowHidePortContextMenu(ShowHideFlags flag, PortViewModel portViewModel)
        {
            PortContextMenu.DataContext = portViewModel;
            ShowHidePopup(flag, PortContextMenu);
        }

        private void ShowHideInCanvasControl(ShowHideFlags flag)
        {
            ShowHidePopup(flag, InCanvasSearchBar);
        }

        private void ShowHideContextMenu(ShowHideFlags flag)
        {
            ShowHidePopup(flag, ContextMenuPopup);
        }

        private void ShowHideGeoScalingPopup(ShowHideFlags flag)
        {
            if (GeoScalingPopup != null)
                ShowHidePopup(flag, GeoScalingPopup);
        }

        private void ShowHidePopup(ShowHideFlags flag, Popup popup)
        {
            // Reset popup display state
            popup.IsOpen = false;
            switch (flag)
            {
                case ShowHideFlags.Hide:
                    break;
                case ShowHideFlags.Show:
                    // Show InCanvas search just in case, when mouse is over workspace.
                    var displayPopup = DynamoModel.IsTestMode || IsMouseOver;

                    if (displayPopup)
                    {
                        if (popup == PortContextMenu)
                        {
                            popup.Child.Visibility = Visibility.Hidden;
                            if (!(PortContextMenu.DataContext is PortViewModel portViewModel)) return;

                            if (portViewModel is OutPortViewModel outPortViewModel)
                            {
                                outPortViewModel.RefreshHideWiresState();

                                if (portViewModel.NodeViewModel.NodeModel is PythonNodeModels.PythonNode)
                                {
                                    outPortViewModel.EnableRenamePort();
                                }
                            }


                            portViewModel.SetupPortContextMenuPlacement(popup);
                        }
                    }

                    // We need to use the dispatcher here to make sure that
                    // the popup is fully updated before we show it.
                    // This was mainly an issue with the PortContextMenu as
                    // it uses a DataTemplate bound to the WorkspaceViewModel
                    // to display the correct content.
                    // If the dispatcher is not used in this scenario when switching
                    // from inputPort context menu to Output port context menu,
                    // the popup will display before the new content is fully rendered
                    this.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => {
                        popup.Child.Visibility = Visibility.Visible;
                        popup.Child.UpdateLayout();
                        popup.IsOpen = displayPopup;
                        popup.CustomPopupPlacementCallback = null;
                    }));

                    ViewModel.InCanvasSearchViewModel.SearchText = string.Empty;
                    ViewModel.InCanvasSearchViewModel.InCanvasSearchPosition = inCanvasSearchPosition;
                    break;
            }
        }

        /// <summary>
        /// Hides all popups in the view, the amount of popup hidden will be different depending on
        /// if the hide view command is triggered on node level or workspace level
        /// </summary>
        public void HideAllPopUp(object sender)
        {
            // First make sure workspace level popups are hidden
            if (InCanvasSearchBar.IsOpen || ContextMenuPopup.IsOpen)
            {
                ShowHideContextMenu(ShowHideFlags.Hide);
                ShowHideInCanvasControl(ShowHideFlags.Hide);
            }

            var imageButtonGeoScalingPopup = Mouse.DirectlyOver as ImageRepeatButton;
            //When imageButtonGeoScalingPopup is null means that the user is clicking the Geometry Scaling button so we should not close the Popup
            if (imageButtonGeoScalingPopup == null && GeoScalingPopup != null && GeoScalingPopup.IsOpen)
            {
                ShowHideGeoScalingPopup(ShowHideFlags.Hide);
            }
            // If triggered on node level, make sure node popups are also hidden
            if(sender is NodeView && PortContextMenu.IsOpen)
            {
                ShowHidePopup(ShowHideFlags.Hide, PortContextMenu);
            }
        }

        internal Point GetCenterPoint()
        {
            var x = outerCanvas.ActualWidth / 2.0;
            var y = outerCanvas.ActualHeight / 2.0;
            var centerPt = new Point(x, y);
            var transform = outerCanvas.TransformToDescendant(WorkspaceElements);
            return transform.Transform(centerPt);
        }

        internal Rect GetVisibleBounds()
        {
            var t = outerCanvas.TransformToDescendant(WorkspaceElements);
            var topLeft = t.Transform(new Point());
            var bottomRight = t.Transform(new Point(outerCanvas.ActualWidth, outerCanvas.ActualHeight));
            return new Rect(topLeft, bottomRight);
        }

        private bool TryGetRenderBounds(out Rect bounds)
        {
            // Rect.Union ignores empty rects, and an empty rect takes the other rect's value.
            bounds = Rect.Empty;

            var dragCanvas = WpfUtilities.ChildOfType<DragCanvas>(this);
            var childrenCount = VisualTreeHelper.GetChildrenCount(dragCanvas);
            for (int index = 0; index < childrenCount; ++index)
            {
                var contentPresenter = VisualTreeHelper.GetChild(dragCanvas, index) as ContentPresenter;
                bounds.Union(GetExportBounds(contentPresenter));
            }

            // Nothing found in the canvas, bail out.
            if (bounds.IsEmpty) return false;

            // Add padding to the edge and make them multiples of two (pad 10px on each side).
            bounds.Width = 20 + ((((int)Math.Ceiling(bounds.Width)) + 1) & ~0x01);
            bounds.Height = 20 + ((((int)Math.Ceiling(bounds.Height)) + 1) & ~0x01);

            return true;
        }

        /// <summary>
        /// Returns the canvas bounds of one workspace item for the image export,
        /// or <see cref="Rect.Empty"/> when the item does not count towards the export size.
        /// </summary>
        private static Rect GetExportBounds(ContentPresenter contentPresenter)
        {
            if (contentPresenter == null || !contentPresenter.Children().Any()) return Rect.Empty;
            if (!IsMeasuredForExport(contentPresenter) || !IsDrawn(contentPresenter.Content)) return Rect.Empty;

            var itemBounds = contentPresenter.Content is ConnectorViewModel connectorViewModel
                ? GetConnectorCurveBounds(connectorViewModel)
                : VisualTreeHelper.GetDescendantBounds(contentPresenter);
            if (itemBounds.IsEmpty) return Rect.Empty;

            // Presenter-local bounds, moved onto the canvas. Wires sit at Left/Top 0.
            // Canvas draws an item with no Left/Top at 0, so treat a missing value the same way.
            var left = (double)contentPresenter.GetValue(Canvas.LeftProperty);
            var top = (double)contentPresenter.GetValue(Canvas.TopProperty);
            itemBounds.Offset(double.IsNaN(left) ? 0 : left, double.IsNaN(top) ? 0 : top);

            return itemBounds;
        }

        /// <summary>
        /// Whether this kind of workspace item counts towards the export size.
        /// </summary>
        private static bool IsMeasuredForExport(ContentPresenter contentPresenter)
        {
            switch (VisualTreeHelper.GetChild(contentPresenter, 0).GetType().Name)
            {
                case "NodeView":
                case "NoteView":
                case "ConnectorPinView":
                case "AnnotationView":
                    return true;

                // Until we completely removed InfoBubbleView (or fixed its broken 
                // size calculation), we will not be including it in our size 
                // calculation here. This means that the info bubble, if any, will 
                // still go beyond the boundaries of the final PNG file. I would 
                // prefer not to add this hack here as it introduces multiple issues 
                // (including NaN for Grid inside the view and the fix would be too 
                // ugly to type in). Suffice to say that InfoBubbleView is not 
                // included in the size calculation for screen capture (work-around 
                // should be obvious).
                // 
                // case "InfoBubbleView":
                //     child = WpfUtilities.ChildOfType<Grid>(child);
                //     break;

                // We do not take anything other than those above 
                // into consideration when the canvas size is measured.
                // Wires are the exception: their template root has no view type of its own.
                default:
                    return contentPresenter.Content is ConnectorViewModel;
            }
        }

        /// <summary>
        /// Wires and pins that are not drawn must not grow the image: those inside a collapsed
        /// group, and hidden ones that are not temporarily shown.
        /// </summary>
        private static bool IsDrawn(object content)
        {
            switch (content)
            {
                case ConnectorViewModel wire:
                    return !wire.IsCollapsed && (!wire.IsHidden || wire.IsTemporarilyDisplayed);
                case ConnectorPinViewModel pin:
                    return !pin.IsCollapsed && (!pin.IsHidden || pin.IsTemporarilyVisible);
                default:
                    return true;
            }
        }

        /// <summary>
        /// Measures a wire by its curve, not by what is drawn. The drawn wire includes a
        /// transparent, wider copy used for clicking, which gets thicker as the user zooms
        /// out and would add empty margin to the export. The padding covers the 3px line
        /// and the end dots. Pins on the wire are measured as their own canvas items.
        /// </summary>
        private static Rect GetConnectorCurveBounds(ConnectorViewModel connectorViewModel)
        {
            var curveBounds = connectorViewModel.ComputedBezierPathGeometry?.Bounds ?? Rect.Empty;
            if (!curveBounds.IsEmpty)
            {
                curveBounds.Inflate(ConnectorCurveBoundsPadding, ConnectorCurveBoundsPadding);
            }
            return curveBounds;
        }

        private static bool IsRenderBoundsValidForExport(Rect bounds)
        {
            if (bounds.Width > MaxExportDimension || bounds.Height > MaxExportDimension)
                return false;

            return true;
        }

        private RenderTargetBitmap GetRender(Rect bounds)
        {
            RenderTargetBitmap rtb;
            var transformReplaced = false;
            TransformGroup currentTransformGroup = null;

            try
            {
                currentTransformGroup = WorkspaceElements.RenderTransform as TransformGroup;
                WorkspaceElements.RenderTransform = new TranslateTransform(10.0 - bounds.X, 10.0 - bounds.Y);
                transformReplaced = true;
                WorkspaceElements.UpdateLayout();

                rtb = new RenderTargetBitmap(((int)bounds.Width),
                    ((int)bounds.Height), 96, 96, PixelFormats.Default);

                rtb.Render(WorkspaceElements);
            }
            catch (Exception ex)
            {
                ViewModel?.DynamoViewModel?.Model?.Logger?.Log("Failed to render the workspace as an image: " + ex);
                return null;
            }
            finally
            {
                // Always restore the original transform so a failed/aborted render does not
                // leave the workspace visually shifted.
                if (transformReplaced)
                {
                    WorkspaceElements.RenderTransform = currentTransformGroup;
                }
            }
            return rtb;
        }

        private ExportImageResult CheckRenderBounds(out Rect bounds)
        {
            if (!TryGetRenderBounds(out bounds)) return ExportImageResult.EmptyDrawing;
            if (!IsRenderBoundsValidForExport(bounds)) return ExportImageResult.NotValidAsImage;

            return ExportImageResult.IsValidAsImage;
        }

        private ExportImageResult TryRenderWorkspaceToPng(out byte[] pngBytes)
        {
            pngBytes = null;
            var result = CheckRenderBounds(out var bounds);
            if (result != ExportImageResult.IsValidAsImage) return result;

            var workspaceRender = GetRender(bounds);
            if (workspaceRender == null) return ExportImageResult.RenderFailed;

            try
            {
                using (var stm = new System.IO.MemoryStream())
                {
                    var pngEncoder = new PngBitmapEncoder();
                    pngEncoder.Frames.Add(BitmapFrame.Create(workspaceRender));
                    pngEncoder.Save(stm);
                    pngBytes = stm.ToArray();
                }
            }
            catch (Exception ex)
            {
                ViewModel?.DynamoViewModel?.Model?.Logger?.Log("Failed to export the workspace as an image: " + ex);
                return ExportImageResult.RenderFailed;
            }
            return ExportImageResult.IsValidAsImage;
        }

        /// <summary>
        /// Checks whether the workspace can be exported as an image. Only measures - nothing is drawn.
        /// </summary>
        /// <returns>The outcome of the check. See <see cref="CheckRenderBounds"/>.</returns>
        internal ExportImageResult ValidateWorkspaceForExport()
        {
            return CheckRenderBounds(out _);
        }

        /// <summary>
        /// Draws the workspace as it is now and writes it to <paramref name="path"/> as a PNG.
        /// The size checks run again, so a change made after <see cref="ValidateWorkspaceForExport"/> is caught.
        /// The image is drawn in memory first, so a failed drawing leaves an existing file untouched.
        /// </summary>
        /// <param name="path">Destination file path for the PNG.</param>
        /// <returns>The outcome of the save.</returns>
        internal ExportImageResult SaveWorkspaceImage(string path)
        {
            var result = TryRenderWorkspaceToPng(out var pngBytes);
            if (result != ExportImageResult.IsValidAsImage) return result;

            try
            {
                System.IO.File.WriteAllBytes(path, pngBytes);
            }
            catch (Exception ex)
            {
                ViewModel?.DynamoViewModel?.Model?.Logger?.Log("Failed to write the workspace image: " + ex);
                return ExportImageResult.WriteFailed;
            }
            return ExportImageResult.IsValidAsImage;
        }

        internal enum ExportImageResult
        {
            EmptyDrawing,
            IsValidAsImage,
            NotValidAsImage,
            RenderFailed,
            WriteFailed
        }

        void OnSelectionCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (ViewModel == null) return;
            ViewModel.NodeFromSelectionCommand.RaiseCanExecuteChanged();
            ViewModel.NodeToCodeCommand.RaiseCanExecuteChanged();
            ViewModel.DynamoViewModel.AddAnnotationCommand.RaiseCanExecuteChanged();
            ViewModel.DynamoViewModel.UngroupAnnotationCommand.RaiseCanExecuteChanged();
            ViewModel.DynamoViewModel.UngroupModelCommand.RaiseCanExecuteChanged();
            ViewModel.DynamoViewModel.AddModelsToGroupModelCommand.RaiseCanExecuteChanged();           
        }

        /// <summary>
        /// This WorkspaceView will be supporting multiple WorkspaceViewModel
        /// E.g. Home Workspace, Custom Workspaces
        /// 
        /// Handler for the DataContextChangedEvent. Handles registration of event listeners.
        /// Called during switching of workspace. 
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void OnWorkspaceViewDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            // Remove before adding registration of event listener to prevent multiple registration 
            // to the same WorkspaceViewModel

            // Remove registration of event listener
            if (e.OldValue != null)
            {
                WorkspaceViewModel oldViewModel = (WorkspaceViewModel)e.OldValue;
                RemoveViewModelsubscriptions(oldViewModel);
            }

            if (ViewModel != null)
            {
                // Adding registration of event listener
                AttachViewModelsubscriptions(ViewModel);
                ViewModel.Loaded();
            }
        }

        private void VmOnWorkspacePropertyEditRequested(WorkspaceModel workspace)
        {
            var customNodeWs = workspace as CustomNodeWorkspaceModel;
            if (customNodeWs != null)
            {
                // copy these strings
                var newName = customNodeWs.Name.Substring(0);
                var newCategory = customNodeWs.Category.Substring(0);
                var newDescription = customNodeWs.Description.Substring(0);

                var args = new FunctionNamePromptEventArgs
                {
                    Name = newName,
                    Description = newDescription,
                    Category = newCategory,
                    CanEditName = false
                };

                this.ViewModel.DynamoViewModel.Model.OnRequestsFunctionNamePrompt(this, args);

                if (args.Success)
                {
                    customNodeWs.SetInfo(
                        args.CanEditName ? args.Name : workspace.Name,
                        args.Category,
                        args.Description);
                }
            }
        }

        private void VmOnRequestSelectionBoxUpdate(object sender, SelectionBoxUpdateArgs e)
        {
            var originalLt = new Point(e.X, e.Y);
            var translatedLt = workBench.TranslatePoint(originalLt, outerCanvas);

            if (e.UpdatedProps.HasFlag(SelectionBoxUpdateArgs.UpdateFlags.Position))
            {
                Canvas.SetLeft(this.selectionBox, translatedLt.X);
                Canvas.SetTop(this.selectionBox, translatedLt.Y);
            }

            if (e.UpdatedProps.HasFlag(SelectionBoxUpdateArgs.UpdateFlags.Dimension))
            {
                var originalRb = new Point(e.X + e.Width, e.Y + e.Height);
                var translatedRb = workBench.TranslatePoint(originalRb, outerCanvas);

                selectionBox.Width = translatedRb.X - translatedLt.X;
                selectionBox.Height = translatedRb.Y - translatedLt.Y;
            }

            if (e.UpdatedProps.HasFlag(SelectionBoxUpdateArgs.UpdateFlags.Visibility))
                selectionBox.Visibility = e.Visibility;

            if (e.UpdatedProps.HasFlag(SelectionBoxUpdateArgs.UpdateFlags.Mode))
            {
                if (e.IsCrossSelection && (null == selectionBox.StrokeDashArray))
                    selectionBox.StrokeDashArray = new DoubleCollection { 4 };
                else if (!e.IsCrossSelection && (null != selectionBox.StrokeDashArray))
                    selectionBox.StrokeDashArray = null;
            }
        }

        public void WorkspacePropertyEditClick(object sender, RoutedEventArgs routedEventArgs)
        {
            var vm = DataContext as WorkspaceViewModel;
            if (vm != null)
            {
                vm.OnWorkspacePropertyEditRequested();
            }
        }

        void vm_RequestAddViewToOuterCanvas(object sender, EventArgs e)
        {
            UserControl view = (UserControl)((e as ViewEventArgs).View);
            outerCanvas.Children.Add(view);
            Canvas.SetBottom(view, 0);
            Canvas.SetRight(view, 0);
        }

        void vm_RequestNodeCentered(object sender, EventArgs e)
        {
            ModelEventArgs args = e as ModelEventArgs;
            ModelBase node = args.Model;

            double x = outerCanvas.ActualWidth / 2.0;
            double y = outerCanvas.ActualHeight / 2.0;

            // apply small perturbation
            // so node isn't right on top of last placed node
            if (currentNodeCascadeOffset > 96.0)
                currentNodeCascadeOffset = 0.0;

            x += currentNodeCascadeOffset;
            y += currentNodeCascadeOffset;

            currentNodeCascadeOffset += 24.0;

            if (args.PositionSpecified)
            {
                x = args.X;
                y = args.Y;
            }

            Point dropPt = new Point(x, y);

            // Transform dropPt from outerCanvas space into zoomCanvas space
            if (args.TransformCoordinates)
            {
                if (workBench != null)
                {
                    var a = outerCanvas.TransformToDescendant(workBench);
                    dropPt = a.Transform(dropPt);
                }
            }

            // center the node at the drop point
            if (!Double.IsNaN(node.Width))
                dropPt.X -= (node.Width / 2.0);

            if (!Double.IsNaN(node.Height))
                dropPt.Y -= (node.Height / 2.0);

            node.X = dropPt.X;
            node.Y = dropPt.Y;
            node.ReportPosition();
        }

        void vm_CurrentOffsetChanged(object sender, EventArgs e)
        {
            zoomBorder.SetTranslateTransformOrigin((e as PointEventArgs).Point);
        }

        void vm_ZoomChanged(object sender, EventArgs e)
        {
            var newZoomScale = (e as ZoomEventArgs).Zoom;
            zoomBorder.SetZoom(newZoomScale);
            if (PortContextMenu.IsOpen)
            {
                DestroyPortContextMenu();
            }

            CheckZoomScaleAndApplyNodeViewCache(newZoomScale);
        }

        #region NodeView_BitmapCache
        private void CheckZoomScaleAndApplyNodeViewCache(double newZoomScale)
        {
            //disable bitmap caching if max zoom scale set to 0, or feature flag was unable to fetch;
            if (ViewModel.MaxZoomScaleForBitmapCache == 0) return;

            if (!ViewModel.NodeCountOptimizationEnabled)
            {
                if (currentRenderScale > 0) // number of nodes reduced below max threshold
                {
                    Dispatcher.BeginInvoke(ClearNodeViewCache, DispatcherPriority.Normal);
                }

                return;
            }

            if (newZoomScale > ViewModel.MaxZoomScaleForBitmapCache)
            {
                if (currentRenderScale > 0)
                {
                    Dispatcher.BeginInvoke(ClearNodeViewCache, DispatcherPriority.Normal);
                }
                
                return;
            }

            var newRenderScale = newZoomScale switch
            {
                <= 0.2 => 0.2,
                <= 0.5 => 0.5,
                _ => 1
            };

            if (Math.Abs(newRenderScale - currentRenderScale) <= 0.01)
            {
                return;
            }

            currentRenderScale = newRenderScale;
            Dispatcher.BeginInvoke(UpdateNodeViewCacheScale, DispatcherPriority.Normal);
        }

        /// <summary>
        /// Clear the node view bitmap cache
        /// </summary>

        private void ClearNodeViewCache()
        {
            var nodes = this.ChildrenOfType<NodeView>();
            foreach (var node in nodes)
            {
                node.CacheMode = null;
            }

            currentRenderScale = -1;
        }

        /// <summary>
        /// Update the node view bitmap cache scale
        /// </summary>
        private void UpdateNodeViewCacheScale()
        {
            var nodes = this.ChildrenOfType<NodeView>();
            foreach (var node in nodes)
            {
                if (node.CacheMode is BitmapCache cache)
                {
                    cache.RenderAtScale = currentRenderScale;
                }
                else
                {
                    // Create a unique BitmapCache for each node to ensure thread-safety and reentrancy.
                    // Sharing a single cache instance across multiple nodes causes race conditions in WPF's
                    // rendering thread, leading to pure virtual function calls during concurrent access.
                    node.CacheMode = new BitmapCache(currentRenderScale);
                }
            }
        }
        #endregion

        void vm_ZoomAtViewportCenter(object sender, EventArgs e)
        {
            double zoom = AdjustZoomForCurrentZoomAmount((e as ZoomEventArgs).Zoom);

            // Limit Zoom
            double resultZoom = ViewModel.Zoom + zoom;
            if (resultZoom < WorkspaceViewModel.ZOOM_MINIMUM)
                resultZoom = WorkspaceViewModel.ZOOM_MINIMUM;
            else if (resultZoom > WorkspaceViewModel.ZOOM_MAXIMUM)
                resultZoom = WorkspaceViewModel.ZOOM_MAXIMUM;

            // Get Viewpoint Center point
            var centerPoint = new Point2D();
            centerPoint.X = outerCanvas.ActualWidth / 2;
            centerPoint.Y = outerCanvas.ActualHeight / 2;

            // Get relative point of ZoomBorder child in relates to viewpoint center point
            var relativePoint = new Point2D();
            relativePoint.X = (centerPoint.X - ViewModel.Model.X) / ViewModel.Zoom;
            relativePoint.Y = (centerPoint.Y - ViewModel.Model.Y) / ViewModel.Zoom;

            ZoomAtViewportPoint(zoom, relativePoint);
        }

        private double AdjustZoomForCurrentZoomAmount(double zoom)
        {
            const double upperLimit = .6;
            const double lowerLimit = .01;

            //quadratic adjustment
            //var adjustedZoom = (lowerLimit + Math.Pow((ViewModel.Model.Zoom / WorkspaceModel.ZOOM_MAXIMUM), 2) * (upperLimit - lowerLimit)) * zoom;

            //linear adjustment
            var adjustedZoom = (lowerLimit + (ViewModel.Zoom / WorkspaceViewModel.ZOOM_MAXIMUM) * (upperLimit - lowerLimit)) * zoom;

            return adjustedZoom;
        }

        void vm_ZoomAtViewportPoint(object sender, EventArgs e)
        {
            double zoom = AdjustZoomForCurrentZoomAmount((e as ZoomEventArgs).Zoom);
            Point2D point = (e as ZoomEventArgs).Point;

            ZoomAtViewportPoint(zoom, point);
        }

        private void ZoomAtViewportPoint(double zoom, Point2D relative)
        {
            // Limit zoom
            double resultZoom = ViewModel.Zoom + zoom;
            if (resultZoom < WorkspaceViewModel.ZOOM_MINIMUM)
                resultZoom = WorkspaceViewModel.ZOOM_MINIMUM;
            else if (resultZoom > WorkspaceViewModel.ZOOM_MAXIMUM)
                resultZoom = WorkspaceViewModel.ZOOM_MAXIMUM;

            double absoluteX, absoluteY;
            absoluteX = relative.X * ViewModel.Zoom + ViewModel.Model.X;
            absoluteY = relative.Y * ViewModel.Zoom + ViewModel.Model.Y;
            var resultOffset = new Point2D();
            resultOffset.X = absoluteX - (relative.X * resultZoom);
            resultOffset.Y = absoluteY - (relative.Y * resultZoom);

            ViewModel.Zoom = resultZoom;
            ViewModel.Model.X = resultOffset.X;
            ViewModel.Model.Y = resultOffset.Y;

            vm_CurrentOffsetChanged(this, new PointEventArgs(resultOffset));
            vm_ZoomChanged(this, new ZoomEventArgs(resultZoom));
        }

        private const double FitViewportPadding = 30;

        // The canvas area a fit uses: inside the padding, and above the AI summary chip so it does not
        // cover the fitted nodes
        private (double Width, double Height) GetFitArea()
        {
            double fitWidth = outerCanvas.ActualWidth - 2 * FitViewportPadding;
            double fitHeight = outerCanvas.ActualHeight - 2 * FitViewportPadding;

            if (aiChangeSummaryChip.ActualHeight > 0)
            {
                fitHeight = Math.Max(fitHeight - aiChangeSummaryChip.ActualHeight - aiChangeSummaryChip.Margin.Bottom, FitViewportPadding);
            }

            return (fitWidth, fitHeight);
        }

        // Centres a node for the AI summary chip's stepper
        private void CenterViewOnStepNode(NodeModel node)
        {
            var (fitWidth, fitHeight) = GetFitArea();
            var zoom = WorkspaceViewModel.StepZoom(ViewModel.Zoom, node.Width, node.Height, fitWidth, fitHeight);
            vm_ZoomToFitView(this, new ZoomEventArgs(new Point2D(node.X, node.Y), node.Width, node.Height, zoom));
        }

        void vm_ZoomToFitView(object sender, EventArgs e)
        {
            ZoomEventArgs zoomArgs = (e as ZoomEventArgs);
            var (fitWidth, fitHeight) = GetFitArea();

            // Find the zoom required for fitview
            double scaleRequired = 1; // 100% zoom
            if (zoomArgs.hasZoom()) // FitView
                scaleRequired = zoomArgs.Zoom;
            else
            {
                double scaleX = fitWidth / zoomArgs.FocusWidth;
                double scaleY = fitHeight / zoomArgs.FocusHeight;
                scaleRequired = scaleX > scaleY ? scaleY : scaleX; // get least zoom required
            }

            scaleRequired = WorkspaceViewModel.ClampZoom(scaleRequired);

            // Center position
            double centerOffsetX = FitViewportPadding + (fitWidth - (zoomArgs.FocusWidth * scaleRequired)) / 2;
            double centerOffsetY = FitViewportPadding + (fitHeight - (zoomArgs.FocusHeight * scaleRequired)) / 2;

            var resultOffset = new Point2D();
            resultOffset.X = -(zoomArgs.Offset.X * scaleRequired) + centerOffsetX;
            resultOffset.Y = -(zoomArgs.Offset.Y * scaleRequired) + centerOffsetY;

            // Apply on model
            ViewModel.Zoom = scaleRequired;
            ViewModel.Model.X = resultOffset.X;
            ViewModel.Model.Y = resultOffset.Y;

            vm_CurrentOffsetChanged(this, new PointEventArgs(resultOffset));
            vm_ZoomChanged(this, new ZoomEventArgs(scaleRequired));
        }

        private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                startMousePosition = e.GetPosition(null);
            }
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (snappedPort != null)
            {
                ViewModel.HandlePortClicked(snappedPort);
            }
            else if (Keyboard.Modifiers != ModifierKeys.Control)
            {
                ViewModel.HandleLeftButtonDown(workBench, e);
            }

            if (!ViewModel.IsDragging) return;

            var nodesToHidePreview = this.ChildrenOfType<NodeView>().Where(view =>
                view.HasPreviewControl && !view.PreviewControl.IsHidden && !view.PreviewControl.StaysOpen);

            foreach (var node in nodesToHidePreview)
            {
                node.PreviewControl.HidePreviewBubble();
            }
        }

        /// <summary>
        /// Handles the event triggered when all preview bubbles in the workspace need to be unpinned
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void vm_UnpinAllPreviewBubblesTriggered(object sender, EventArgs e)
        {
            var nodesWithPinnedPreview = this.ChildrenOfType<NodeView>()
                .Where(view => view.HasPreviewControl && view.PreviewControl.StaysOpen);

            foreach (var node in nodesWithPinnedPreview)
            {
                node.PreviewControl.UnpinPreviewBubble();
            }
        }

        private void OnCanvasMouseDown(object sender, MouseButtonEventArgs e)
        {
            ContextMenuPopup.IsOpen = false;
            InCanvasSearchBar.IsOpen = false;
            if (GeoScalingPopup != null)
                GeoScalingPopup.IsOpen = false;
            
            if(PortContextMenu.IsOpen) DestroyPortContextMenu();

            if (!ViewModel.IsConnecting && !ViewModel.IsPanning && e.MiddleButton == MouseButtonState.Pressed)
            {
                ViewModel.RequestTogglePanMode();
            }
        }
        private void WorkspaceView_Loaded(object sender, RoutedEventArgs e)
        {
            if (ownerWindow != null)
            {
                ownerWindow.Deactivated -= OwnerWindow_Deactivated;
                ownerWindow.StateChanged -= OwnerWindow_StateChanged;
            }

            ownerWindow = Window.GetWindow(this);
            if (ownerWindow != null)
            {
                ownerWindow.Deactivated += OwnerWindow_Deactivated;
                ownerWindow.StateChanged += OwnerWindow_StateChanged;
            }

            RequestAIHaloVisibilityCheck();
        }

        private void WorkspaceView_Unloaded(object sender, RoutedEventArgs e)
        {
            if (ownerWindow != null)
            {
                ownerWindow.Deactivated -= OwnerWindow_Deactivated;
                ownerWindow.StateChanged -= OwnerWindow_StateChanged;
                ownerWindow = null;
            }

            aiHaloCheckTimer?.Stop();
        }

        #region AI-touched glow clock (DYN-11005)

        /// <summary>
        /// How long the view must stay still before glows waiting for their node to come on screen
        /// are checked. Groups nodes that come on screen together, keeps panning cheap, and lets a
        /// node that only flashes past during a fast pan keep its glow for later.
        /// </summary>
        internal static readonly TimeSpan AIHaloCheckDelay = TimeSpan.FromMilliseconds(150);

        private DispatcherTimer aiHaloCheckTimer;
        private bool isDisposed;

        /// <summary>
        /// Checks for glows to start once the view has settled; see <see cref="AIHaloCheckDelay"/>.
        /// Each request restarts the wait. Safe to call off the UI thread.
        /// </summary>
        internal void RequestAIHaloVisibilityCheck()
        {
            if (isDisposed) return;

            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(RequestAIHaloVisibilityCheck));
                return;
            }

            if (aiHaloCheckTimer == null)
            {
                aiHaloCheckTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
                {
                    Interval = AIHaloCheckDelay
                };
                aiHaloCheckTimer.Tick += AIHaloCheckTimer_Tick;
            }

            aiHaloCheckTimer.Stop();
            aiHaloCheckTimer.Start();
        }

        private void AIHaloCheckTimer_Tick(object sender, EventArgs e)
        {
            aiHaloCheckTimer.Stop();
            CheckAIHaloVisibility();
        }

        /// <summary>
        /// Starts the glow of every waiting node that is now on screen. Nothing starts while this view
        /// is hidden (another tab), the Home page covers it, or the window is minimized. Internal for tests.
        /// </summary>
        /// <returns>The nodes whose glow started, in the order they start.</returns>
        internal IReadOnlyList<NodeViewModel> CheckAIHaloVisibility()
        {
            if (ViewModel == null
                || !IsVisible
                || ViewModel.DynamoViewModel?.ShowStartPage == true
                || outerCanvas.ActualWidth <= 0
                || outerCanvas.ActualHeight <= 0
                || Window.GetWindow(this)?.WindowState == WindowState.Minimized)
            {
                return Array.Empty<NodeViewModel>();
            }

            return ViewModel.StartAIHaloGlowsInView(GetVisibleBounds());
        }

        private void ZoomBorder_ViewSettingsChanged(ViewSettingsChangedEventArgs args)
        {
            RequestAIHaloVisibilityCheck();
        }

        private void OuterCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            RequestAIHaloVisibilityCheck();
        }

        private void WorkspaceView_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible)
            {
                RequestAIHaloVisibilityCheck();
            }
        }

        private void OwnerWindow_StateChanged(object sender, EventArgs e)
        {
            RequestAIHaloVisibilityCheck();
        }

        #endregion

        private void OwnerWindow_Deactivated(object sender, EventArgs e)
        {
            DestroyPortContextMenu();
        }

        /// <summary>
        /// Closes the port's context menu and sets its references to null.
        /// </summary>
        private void DestroyPortContextMenu() => PortContextMenu.IsOpen = false;
        
        private void OnMouseRelease(object sender, MouseButtonEventArgs e)
        {
            if (e == null) return; // in certain bizarre cases, e can be null

            snappedPort = null;
            if (ViewModel == null) return;

            // check IsInIdleState and IsPanning before finishing an action with HandleMouseRelease
            var returnToSearch = (ViewModel.IsInIdleState || ViewModel.IsPanning)
                && e.ChangedButton == MouseButton.Right && Keyboard.Modifiers == ModifierKeys.Control;

            ViewModel.HandleMouseRelease(workBench, e);
            ContextMenuPopup.IsOpen = false;
            if (GeoScalingPopup != null)
                GeoScalingPopup.IsOpen = false;
            if (returnToSearch)
            {
                ViewModel.DynamoViewModel.CurrentSpaceViewModel.InCanvasSearchViewModel.OnRequestFocusSearch();
            }
            else if (e.ChangedButton == MouseButton.Right && e.OriginalSource == zoomBorder)
            {
                // Setting the focus back to workspace explicitly as the workspace-focus is lost after interacting with a WebView2 component.
                this.Focusable = true;
                this.Focus();

                // open if workspace is right-clicked itself 
                // (not node, note, not buttons from viewControlPanel such as zoom, pan and so on)
                ContextMenuPopup.IsOpen = true;
            }

            // Only toggle pan mode if we were not connecting a port and were panning using middle mouse button.
            if (!ViewModel.IsConnecting && ViewModel.IsPanning && e.ChangedButton == MouseButton.Middle && e.ButtonState == MouseButtonState.Released)
            {
                ViewModel.RequestTogglePanMode();
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            this.snappedPort = null;

            bool mouseMessageHandled = false;

            // If we are currently connecting and there is an active 
            // connector, redraw it to match the new mouse coordinates.
            if (ViewModel.IsSnapping)
            {
                if (ViewModel.portViewModel != null)
                {
                    if (ViewModel.CheckActiveConnectorCompatibility(ViewModel.portViewModel))
                    {
                        mouseMessageHandled = true;
                        ViewModel.HandleMouseMove(workBench, ViewModel.portViewModel.Center);
                    }
                }
                else
                    ViewModel.CurrentCursor = CursorLibrary.GetCursor(CursorSet.ArcSelect);
            }

            // If selection is going to be dragged and ctrl is pressed.
            if (ViewModel.IsDragging && Keyboard.Modifiers == ModifierKeys.Control)
            {
                var currentMousePosition = e.GetPosition(null);

                // Set initialMousePosition here, so that we can use it in OnDragOver.
                initialMousePosition = e.GetPosition(WorkspaceElements);

                // Check that current mouse position is far enough from start position.
                var canDrag =
                    (Math.Abs(currentMousePosition.X - startMousePosition.X) >
                     SystemParameters.MinimumHorizontalDragDistance) &&
                    (Math.Abs(currentMousePosition.Y - startMousePosition.Y) >
                     SystemParameters.MinimumVerticalDragDistance) &&
                    e.OriginalSource is DragCanvas;

                if (canDrag)
                {
                    DragAndDrop(e.GetPosition(WorkspaceElements));
                    mouseMessageHandled = true;
                }
            }

            if (!mouseMessageHandled)
            {
                ViewModel.HandleMouseMove(workBench, e);
            }
        }

        /// <summary>
        /// Drag and drop nodes, notes, annotations and connectors.
        /// </summary>
        /// <param name="mouse">Relative position to WorkspaceElements</param>
        private void DragAndDrop(Point mouse)
        {
            // disable clearing selection while dragged data is being generated
            // new AnnotationViewModel unnecessarily clears selection 
            DynamoSelection.Instance.ClearSelectionDisabled = true;
            var selection = DynamoSelection.Instance.Selection;
            var nodes = selection.OfType<NodeModel>();
            var notes = selection.OfType<NoteModel>();
            var pins = selection.OfType<ConnectorPinModel>();
            var annotations = selection.OfType<AnnotationModel>();

            var connectors = nodes.SelectMany(n =>
                n.OutPorts.SelectMany(port => port.Connectors)
                    .Where(c => c.End != null && c.End.Owner.IsSelected)).Distinct();

            // set list of selected viewmodels
            draggedData = connectors.Select(c => (ViewModelBase)new ConnectorViewModel(ViewModel, c))
                .Concat(pins.Select(p=> new ConnectorPinViewModel(ViewModel, p)))
                .Concat(notes.Select(n => new NoteViewModel(ViewModel, n)))
                .Concat(annotations.Select(a => new AnnotationViewModel(ViewModel, a)))
                .Concat(nodes.Select(n =>
                {
                    var node = this.ChildrenOfType<NodeView>()
                        .FirstOrDefault(view => view.ViewModel.NodeModel == n);
                    if (node == null) return new NodeViewModel(ViewModel, n);

                    var nodeRect = node.nodeBorder;
                    var size = new Size(nodeRect.ActualWidth, nodeRect.ActualHeight);
                    // set fixed size for dragged nodes, 
                    // so that they will correspond to origin nodes
                    return new NodeViewModel(ViewModel, n, size);
                })).ToList();

            var locatableModels = nodes.Concat<ModelBase>(notes).Concat<ModelBase>(pins);
            var minX = locatableModels.Any() ? locatableModels.Min(mb => mb.X) : 0;
            var minY = locatableModels.Any() ? locatableModels.Min(mb => mb.Y) : 0;
            // compute offset to correctly place selected items right under mouse cursor 
            var mouseOffset = new Point2D(mouse.X - minX, mouse.Y - minY);

            DynamoSelection.Instance.ClearSelectionDisabled = false;
            DragDrop.DoDragDrop(this, mouseOffset, DragDropEffects.Copy);

            // remove dragged selection view 
            if (draggedAdorner != null)
            {
                draggedData = null;
                draggedAdorner.Detach();
                draggedAdorner = null;
            }
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            var currentPosition = e.GetPosition(WorkspaceElements);
            // create adorner if it is necessary
            if (draggedAdorner == null)
            {
                var adornerLayer = AdornerLayer.GetAdornerLayer(WorkspaceElements);
                draggedAdorner = new DraggedAdorner(draggedData,
                    draggedSelectionTemplate, WorkspaceElements, adornerLayer);
            }

            var zoom = ViewModel.Zoom;

            var xOffset = currentPosition.X - initialMousePosition.X;
            var yOffset = currentPosition.Y - initialMousePosition.Y;
            // compute (x; y) so that dragged selection has mouse cursor 
            // in the same place as origin selection does
            var x = xOffset * zoom;
            var y = yOffset * zoom;

            // compute bounds of dragged content so that it does not go outside dragged canvas
            var x1 = -ViewModel.Model.X / zoom - xOffset;
            var y1 = -ViewModel.Model.Y / zoom - yOffset;
            var x2 = WorkspaceElements.RenderSize.Width / zoom;
            var y2 = WorkspaceElements.RenderSize.Height / zoom;
            var bounds = new Rect(x1, y1, x2, y2);
            draggedAdorner.SetPosition(x, y, bounds);
        }

        /// <summary>
        /// Centers the view on a node by changing the workspace's CurrentOffset.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        internal void CenterViewOnElement(object sender, EventArgs e)
        {
            this.Dispatcher.BeginInvoke((Action)delegate
                {

                    var vm = (DataContext as WorkspaceViewModel);

                    var n = (e as ModelEventArgs).Model;

                    if (workBench != null)
                    {
                        var b = workBench.TransformToAncestor(outerCanvas);

                        Point outerCenter = new Point(outerCanvas.ActualWidth / 2, outerCanvas.ActualHeight / 2);
                        Point nodeCenterInCanvas = new Point(n.X + n.Width / 2, n.Y + n.Height / 2);
                        Point nodeCenterInOverlay = b.Transform(nodeCenterInCanvas);

                        double deltaX = nodeCenterInOverlay.X - outerCenter.X;
                        double deltaY = nodeCenterInOverlay.Y - outerCenter.Y;
                        
                        vm.Model.X -= deltaX;
                        vm.Model.Y -= deltaY;

                        zoomBorder.SetTranslateTransformOrigin(new Point2D(vm.Model.X, vm.Model.Y));
                    }
                });
        }

        private void workBench_OnLoaded(object sender, RoutedEventArgs e)
        {
            workBench = sender as DragCanvas;
            workBench.owningWorkspace = this;
        }

        private void OnWorkspaceDrop(object sender, DragEventArgs e)
        {

            var mousePosition = e.GetPosition(WorkspaceElements);
            var pointObj = e.Data.GetData(typeof(Point2D));
            if (pointObj is Point2D)
            {
                var offset = (Point2D)pointObj;
                // compute a point where (minX, minY) will be pasted -
                // location of selection top left corner
                var targetX = mousePosition.X - offset.X;
                var targetY = mousePosition.Y - offset.Y;
                var targetPoint = new Point2D(targetX, targetY);

                ViewModel.PasteSelection(targetPoint);

                return;
            }

            var nodeInfo = e.Data.GetData(typeof(DragDropNodeSearchElementInfo)) as DragDropNodeSearchElementInfo;
            if (nodeInfo == null)
                return;

            var nodeModel = nodeInfo.SearchElement.CreateNode();
            ViewModel.DynamoViewModel.ExecuteCommand(new DynamoModel.CreateNodeCommand(
                nodeModel, mousePosition.X, mousePosition.Y, false, true));
        }

        private void OnInCanvasSearchContextMenuKeyDown(object sender, KeyEventArgs e)
        {
            var contextMenu = sender as Popup;
            if (e.Key == Key.Enter)
            {
                ViewModel.InCanvasSearchViewModel.InCanvasSearchPosition = inCanvasSearchPosition;
                if (contextMenu != null)
                    contextMenu.IsOpen = false;
            }
        }

        /// <summary>
        /// MouseUp is used to close context menu. Only if original sender was Thumb(i.e. scroll bar),
        /// then context menu is left open.
        /// Or if original sender was TextBox, then context menu is left open as well.
        /// </summary>
        private void OnInCanvasSearchContextMenuMouseUp(object sender, MouseButtonEventArgs e)
        {
            var contextMenu = sender as Popup;
            if (!(e.OriginalSource is Thumb) && !(e.OriginalSource is TextBox)
                && contextMenu != null)
            {
                contextMenu.IsOpen = false;
            }
        }

        /// <summary>
        /// MouseDown is used to set place, where node will be created.
        /// </summary>
        private void OnInCanvasSearchContextMenuMouseDown(object sender, MouseButtonEventArgs e)
        {
            ViewModel.InCanvasSearchViewModel.InCanvasSearchPosition = inCanvasSearchPosition;
        }

        /// <summary>
        /// Determines position of mouse, when user clicks on canvas.
        /// Both left and right mouse clicks.
        /// </summary>
        private void OnCanvasClicked(object sender, MouseButtonEventArgs e)
        {
            inCanvasSearchPosition = Mouse.GetPosition(this.WorkspaceElements);
        }

        private void OnContextMenuOpened(object sender, EventArgs e)
        {
            // If in-canvas search box is open already, close it
            // to avoid opening multiple instances.
            if (InCanvasSearchBar.IsOpen)
            {
                InCanvasSearchBar.IsOpen = false;
            }
            ViewModel.InCanvasSearchViewModel.SearchText = string.Empty;
            AddPythonEngineOptions(PythonEngineMenu);
            //Don't shrink. This prevents the popup menu from jumping when the height of the internal items is reduced.
            ContextMenuStackView.MinHeight = 0;
            this.Dispatcher.BeginInvoke(() =>
            {
                ContextMenuStackView.MinHeight = ContextMenuStackView.ActualHeight;
            }, DispatcherPriority.Loaded);
        }
        private void OnContextMenuClosed(object sender, EventArgs e)
        {
            foreach (var item in PythonEngineMenu.Items.Cast<MenuItem>())
            {
                item.Click -= UpdateSelectedPythonNodeEngines;
            }
            PythonEngineMenu.Items.Clear();
        }

        private void AddPythonEngineOptions(MenuItem contextMenuItem)
        {
            var pythonEngineVersionMenu = contextMenuItem;
            var selectedNodes = ViewModel.DynamoViewModel.GetSelectedPythonNodes();
            PythonEngineManager.Instance.AvailableEngines.ToList().ForEach(engineName => ViewModel.DynamoViewModel.AddPythonEngineToMenuItems(selectedNodes, pythonEngineVersionMenu, UpdateSelectedPythonNodeEngines, engineName.Name));
        }

        private void UpdateSelectedPythonNodeEngines(object sender, EventArgs e)
        {
            if (sender is MenuItem menuItem)
            {
                var selectedNodes = ViewModel.DynamoViewModel.GetSelectedPythonNodes();
                selectedNodes.ForEach(pythonNodeModel =>
                {
                    ViewModel.DynamoViewModel.UpdatePythonNodeEngine(pythonNodeModel, (string)menuItem.Header);
                });
            }
        }

        private void OnGeometryScaling_Click(object sender, RoutedEventArgs e)
        {
            if (GeoScalingPopup == null)
            {
                GeoScalingPopup = new GeometryScalingPopup(ViewModel.DynamoViewModel);
                GeoScalingPopup.Placement = PlacementMode.Bottom;
                GeoScalingPopup.PlacementTarget = geometryScalingButton;
            }
            GeoScalingPopup.IsOpen = true;
        }

        public void Dispose()
        {
            isDisposed = true;
            RemoveViewModelsubscriptions(ViewModel);
            DataContextChanged -= OnWorkspaceViewDataContextChanged;
            Loaded -= WorkspaceView_Loaded;
            Unloaded -= WorkspaceView_Unloaded;
            zoomBorder.ViewSettingsChanged -= ZoomBorder_ViewSettingsChanged;
            outerCanvas.SizeChanged -= OuterCanvas_SizeChanged;
            IsVisibleChanged -= WorkspaceView_IsVisibleChanged;
            if (aiHaloCheckTimer != null)
            {
                aiHaloCheckTimer.Stop();
                aiHaloCheckTimer.Tick -= AIHaloCheckTimer_Tick;
                aiHaloCheckTimer = null;
            }
            if (ownerWindow != null)
            {
                ownerWindow.Deactivated -= OwnerWindow_Deactivated;
                ownerWindow.StateChanged -= OwnerWindow_StateChanged;
                ownerWindow = null;
            }
        }
    }
}
