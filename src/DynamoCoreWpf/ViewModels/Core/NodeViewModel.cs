using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Dynamo.Configuration;
using Dynamo.Engine.CodeGeneration;
using Dynamo.Graph;
using Dynamo.Graph.Nodes;
using Dynamo.Graph.Nodes.CustomNodes;
using Dynamo.Graph.Nodes.ZeroTouch;
using Dynamo.Graph.Workspaces;
using Dynamo.Logging;
using Dynamo.Models;
using Dynamo.Selection;
using Dynamo.Wpf.ViewModels.Core;
using Newtonsoft.Json;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace Dynamo.ViewModels
{
    /// <summary>
    /// Interaction logic for dynControl.xaml
    /// </summary>

    public partial class NodeViewModel : ViewModelBase
    {
        #region delegates
        public delegate void SetToolTipDelegate(string message);
        public delegate void NodeDialogEventHandler(object sender, NodeDialogEventArgs e);
        public delegate void SnapInputEventHandler(PortViewModel portViewModel);
        public delegate void PreviewPinStatusHandler(bool pinned);

        internal delegate void NodeAutoCompletePopupEventHandler(Window window, PortModel portType, double spacing);
        internal delegate void NodeClusterAutoCompletePopupEventHandler(Window window, double spacing);
        internal delegate void PortContextMenuPopupEventHandler(Popup popup);
        #endregion

        #region events
        public event SnapInputEventHandler SnapInputEvent;
        #endregion

        [JsonIgnore]
        public Action OnMouseLeave;

        #region private members

        ObservableCollection<PortViewModel> inPorts = new ObservableCollection<PortViewModel>();
        ObservableCollection<PortViewModel> outPorts = new ObservableCollection<PortViewModel>();
        NodeModel nodeLogic;
        private int zIndex = Configurations.NodeStartZIndex;
        private string astText = string.Empty;
        private bool isexplictFrozen;
        private bool canToggleFrozen = true;
        private bool isRenamed = false;
        private bool isNodeInCollapsedGroup = false;
        private const string WatchNodeName = "Watch";
        private bool nodeHoveringState;
        private bool isHidden;
        private const int DocumentBrowserRefreshDebounceMs = 300;
        private Wpf.Utilities.ActionDebouncer delayDocumentBrowserRefresh
          = new Wpf.Utilities.ActionDebouncer(null);
        private int delayDocumentBrowserRefreshTime = DocumentBrowserRefreshDebounceMs;
        #endregion

        #region public members

        /// <summary>
        /// Returns NodeModel ID
        /// </summary>
        [JsonConverter(typeof(IdToGuidConverter))]
        [JsonProperty(Order = 1)]
        public Guid Id
        {
            get { return NodeModel.GUID; }
        }

        [JsonIgnore]
        public readonly DynamoViewModel DynamoViewModel;

        [JsonIgnore]
        public readonly WorkspaceViewModel WorkspaceViewModel;

        [JsonIgnore]
        public readonly Size? PreferredSize;

        private bool previewPinned;
        [JsonIgnore]
        public bool PreviewPinned
        {
            get { return previewPinned; }
            set
            {
                if (previewPinned == value) return;
                previewPinned = value;

                DynamoViewModel.ExecuteCommand(
                    new DynamoModel.UpdateModelValueCommand(
                        System.Guid.Empty, NodeModel.GUID, "PreviewPinned", previewPinned.ToString()));
            }
        }

        [JsonIgnore]
        public NodeModel NodeModel { get { return nodeLogic; } private set { nodeLogic = value; } }

        [JsonIgnore]
        public LacingStrategy ArgumentLacing
        {
            get { return nodeLogic.ArgumentLacing; }
        }

        [JsonIgnore]
        public NodeModel NodeLogic
        {
            get { return nodeLogic; }
        }

        [JsonIgnore]
        public InfoBubbleViewModel ErrorBubble { get; set; }

        [JsonIgnore]
        public ObservableCollection<PortViewModel> InPorts
        {
            get { return inPorts; }
            set
            {
                inPorts = value;
                RaisePropertyChanged("InPorts");
            }
        }

        [JsonIgnore]
        public ObservableCollection<PortViewModel> OutPorts
        {
            get { return outPorts; }
            set
            {
                outPorts = value;
                RaisePropertyChanged("OutPorts");
            }
        }

        [JsonIgnore]
        public bool IsSelected
        {
            get
            {
                return nodeLogic.IsSelected;
            }
        }

        [JsonIgnore]
        public bool IsInput
        {
            get
            {
                return nodeLogic.IsInputNode;
            }
        }

        [JsonProperty(Order = 3)]
        public bool IsSetAsInput
        {
            get
            {
                return nodeLogic.IsSetAsInput;
            }
            set
            {
                if (nodeLogic.IsSetAsInput != value)
                {
                    DynamoViewModel.ExecuteCommand(new DynamoModel.UpdateModelValueCommand(
                        Guid.Empty, NodeModel.GUID, nameof(IsSetAsInput), value.ToString()));

                    RaisePropertyChanged(nameof(IsSetAsInput));
                    Analytics.TrackEvent(Actions.Set, Categories.NodeContextMenuOperations, "AsInput");
                }
            }
        }

        [JsonIgnore]
        public bool IsOutput
        {
            get
            {
                return nodeLogic.IsOutputNode;
            }
        }

        [JsonProperty(Order = 4)]
        public bool IsSetAsOutput
        {
            get
            {
                return nodeLogic.IsSetAsOutput;
            }
            set
            {
                if (nodeLogic.IsSetAsOutput != value)
                {
                    DynamoViewModel.ExecuteCommand(new DynamoModel.UpdateModelValueCommand(
                        Guid.Empty, NodeModel.GUID, nameof(IsSetAsOutput), value.ToString()));

                    RaisePropertyChanged(nameof(IsSetAsOutput));
                    Analytics.TrackEvent(Actions.Set, Categories.NodeContextMenuOperations, "AsOutput");
                }
            }
        }


        /// <summary>
        /// The Name of the nodemodel this view points to
        /// this is the name of the node as it is displayed in the UI.
        /// </summary>
        [JsonProperty(Order = 2)]
        public string Name
        {
            get
            {
                IsRenamed = OriginalName != nodeLogic.Name;
                return nodeLogic.Name;
            }
            set { nodeLogic.Name = value; }
        }

        /// <summary>
        /// The original name of the node. Notice this property will return
        /// current node name if the node is dummy node or unloaded custom node.
        /// </summary>
        [JsonIgnore]
        public string OriginalName
        {
            get { return nodeLogic.GetOriginalName(); }
        }

        /// <summary>
        /// Returns the Package name of the node, if it comes from a package
        /// </summary>
        [JsonIgnore]
        public string PackageName
        {
            get
            {
                var packageInfo = DynamoViewModel.Model.CurrentWorkspace.GetNodePackage(nodeLogic);
                return nodeLogic.GetPackageName(packageInfo);
            }
        }

        /// <summary>
        /// If a node has been renamed. Notice this boolean will be disabled
        /// (always false) if the node is dummy node or unloaded custom node.
        /// </summary>
        [JsonIgnore]
        public bool IsRenamed
        {
            get { return isRenamed; }
            set
            {
                if (isRenamed != value)
                {
                    isRenamed = value;
                    RaisePropertyChanged(nameof(IsRenamed));
                }
            }
        }

        [JsonIgnore]
        public ElementState State
        {
            get { return nodeLogic.State; }
        }

        /// <summary>
        /// The total number of info/warnings/errors dismissed by the user on this node.
        /// This is displayed on the node by a little icon beside the Context Menu button.
        /// </summary>
        [JsonIgnore]
        public int NumberOfDismissedAlerts
        {
            get => DismissedAlerts.Count;
        }

        [JsonIgnore]
        public string Description
        {
            get { return nodeLogic.Description; }
        }

        [JsonIgnore]
        public bool IsCustomFunction
        {
            get { return nodeLogic.IsCustomFunction ? true : false; }
        }

        /// <summary>
        /// Element's left position is two-way bound to this value
        /// </summary>
        [JsonIgnore]
        public double Left
        {
            get { return nodeLogic.X; }
            set
            {
                nodeLogic.X = value;
                RaisePropertyChanged("Left");
            }
        }

        /// <summary>
        /// Element's top position is two-way bound to this value
        /// </summary>
        [JsonIgnore]
        public double Top
        {
            get { return nodeLogic.Y; }
            set
            {
                nodeLogic.Y = value;
                RaisePropertyChanged("Top");
            }
        }

        /// <summary>
        /// ZIndex is used to order nodes, when some node is clicked.
        /// This selected node should be moved above others.
        /// Start value of zIndex is 3, because 1 is for groups and 2 is for connectors.
        /// Nodes should be always at the top.
        /// 
        /// Static is used because every node should know what is the highest z-index right now.
        /// </summary>
        internal static int StaticZIndex = Configurations.NodeStartZIndex;

        /// <summary>
        /// ZIndex represents the order on the z-plane in which nodes appear.
        /// </summary>
        [JsonIgnore]
        public int ZIndex
        {
            get { return zIndex; }
            set
            {
                zIndex = value;
                RaisePropertyChanged("ZIndex");
                if (ErrorBubble == null) return;
                ErrorBubble.ZIndex = zIndex + 1;
            }
        }

        /// <summary>
        /// Input grid's enabled state is now bound to this property
        /// which tracks the node model's InteractionEnabled property
        /// </summary>
        [JsonIgnore]
        public bool IsInteractionEnabled
        {
            get { return true; }
        }

        [JsonProperty("ShowGeometry", Order = 6)]
        public bool IsVisible
        {
            get
            {
                return nodeLogic.IsVisible;
            }
        }

        /// <summary>
        ///     This property controls node view visibility in canvas.
        /// </summary>
        [JsonIgnore]
        public bool IsHidden
        {
            get => isHidden;
            set
            {
                if (isHidden != value)
                {
                    isHidden = value;
                    RaisePropertyChanged(nameof(IsHidden));
                    if (!value) RequestAIHaloCheckIfWaiting();
                }
            }
        }

        /// <summary>
        /// Determines whether or not the semi-transparent overlay is displaying on the node.
        /// This reflects whether the node is in a info/warning/error/frozen state
        /// </summary>
        [JsonIgnore]
        public bool NodeOverlayVisible => IsFrozen;

        /// <summary>
        /// Determines whether the node is showing a bar at its base, indicating that the
        /// node has undismissed info/warning/error messages.
        /// </summary>
        [JsonIgnore]
        public bool NodeWarningBarVisible => (ErrorBubble != null && ErrorBubble.DoesNodeDisplayMessages) || IsVisible == false;

        /// <summary>
        /// The color of the warning bar: blue for info, orange for warnings, red for errors.
        /// </summary>
        [JsonIgnore]
        public SolidColorBrush WarningBarColor
        {
            get => warningBarColor;
            internal set
            {
                if (warningBarColor != value)
                {
                    warningBarColor = value;
                    RaisePropertyChanged(nameof(WarningBarColor));
                }
            }
        }

        /// <summary>
        /// Determines the color of the node's visual overlay, which displays
        /// if the node is in a Frozen, Info, Error or Warning state.
        /// </summary>
        [JsonIgnore]
        public SolidColorBrush NodeOverlayColor
        {
            get => nodeOverlayColor;
            internal set
            {
                if (nodeOverlayColor != value)
                {
                    nodeOverlayColor = value;
                    RaisePropertyChanged(nameof(NodeOverlayColor));
                }
            }
        }

        [JsonIgnore]
        public Visibility PeriodicUpdateVisibility
        {
            get
            {
                return nodeLogic.CanUpdatePeriodically
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }

        [JsonIgnore]
        public bool EnablePeriodicUpdate
        {
            get { return nodeLogic.CanUpdatePeriodically; }
            set { nodeLogic.CanUpdatePeriodically = value; }
        }

        [JsonIgnore]
        public bool ShowsVisibilityToggles
        {
            get { return true; }
        }

        [JsonIgnore]
        public bool IsPreviewInsetVisible
        {
            get { return WorkspaceViewModel.Model is HomeWorkspaceModel && nodeLogic.ShouldDisplayPreview; }
        }

        [JsonIgnore]
        public bool ShouldShowGlyphBar
        {
            get { return IsPreviewInsetVisible || ArgumentLacing != LacingStrategy.Disabled; }
        }

        /// <summary>
        /// Enable or disable text labels on nodes.
        /// </summary>
        [JsonIgnore]
        public bool IsDisplayingLabels
        {
            get { return nodeLogic.DisplayLabels; }
            set
            {
                if (nodeLogic.DisplayLabels != value)
                {
                    DynamoViewModel.ExecuteCommand(new DynamoModel.UpdateModelValueCommand(
                    Guid.Empty, NodeModel.GUID, nameof(nodeLogic.DisplayLabels), value.ToString()));

                    RaisePropertyChanged(nameof(IsDisplayingLabels));
                    Analytics.TrackEvent(Actions.Show, Categories.NodeContextMenuOperations, "Labels");
                }
            }
        }

        [JsonIgnore]
        public bool CanDisplayLabels
        {
            get
            {
                //lock (nodeLogic.RenderPackagesMutex)
                //{
                //    return nodeLogic.RenderPackages.Any(y => ((RenderPackage)y).IsNotEmpty());
                //}

                return true;
            }
        }

        [JsonIgnore]
        public string ASTText
        {
            get { return astText; }
            set
            {
                astText = value;
                RaisePropertyChanged("ASTText");
            }
        }

        [JsonIgnore]
        public bool ShowDebugASTs
        {
            get { return DynamoViewModel.Model.DebugSettings.ShowDebugASTs; }
            set
            {
                DynamoViewModel.Model.DebugSettings.ShowDebugASTs = value;
            }
        }

        [JsonIgnore]
        public bool WillForceReExecuteOfNode
        {
            get
            {
                return NodeModel.NeedsForceExecution;
            }
        }

        private bool showExectionPreview;
        [JsonIgnore]
        public bool ShowExecutionPreview
        {
            get
            {
                return showExectionPreview;
            }
            set
            {
                showExectionPreview = value;
                RaisePropertyChanged("ShowExecutionPreview");
                RaisePropertyChanged("PreviewState");
            }
        }

        [JsonIgnore]
        public PreviewState PreviewState
        {
            get
            {
                if (ShowExecutionPreview)
                {
                    return PreviewState.ExecutionPreview;
                }

                if (NodeModel.IsSelected)
                {
                    return PreviewState.Selection;
                }

                return PreviewState.None;
            }
        }

        /// <summary>
        /// This is used to determine if there is
        /// a node hovering over this group.
        /// When this is true the views nodeHoveringStateBorder
        /// is activated.
        /// </summary>
        [JsonIgnore]
        public bool NodeHoveringState
        {
            get => nodeHoveringState;
            set
            {
                if (nodeHoveringState == value)
                {
                    return;
                }

                nodeHoveringState = value;
                RaisePropertyChanged(nameof(NodeHoveringState));
            }
        }

        private bool isNodeNewlyAdded;
        private ImageSource imageSource;
        private string imgGlyphOneSource;
        private string imgGlyphTwoSource;
        private string imgGlyphThreeSource;
        private SolidColorBrush warningBarColor;
        private SolidColorBrush nodeOverlayColor;

        private static readonly string warningGlyph = "/DynamoCoreWpf;component/UI/Images/NodeStates/alert-64px.png";
        private static readonly string errorGlyph = "/DynamoCoreWpf;component/UI/Images/NodeStates/error-64px.png";
        private static readonly string infoGlyph = "/DynamoCoreWpf;component/UI/Images/NodeStates/info-64px.png";
        private static readonly string previewGeometryGlyph = "/DynamoCoreWpf;component/UI/Images/NodeStates/hidden-64px.png";
        private static readonly string previewClusterGlyph = "/DynamoCoreWpf;component/UI/Images/NodeStates/transient-light-64px.png";
        private static readonly string frozenGlyph = "/DynamoCoreWpf;component/UI/Images/NodeStates/frozen-64px.png";
        private static readonly string packageGlyph = "/DynamoCoreWpf;component/UI/Images/NodeStates/package-64px.png";
        private static readonly string aiGlyph = "/DynamoCoreWpf;component/UI/Images/ai-badge-96px.png";

        [JsonIgnore]
        public bool IsNodeAddedRecently
        {
            get
            {
                return isNodeNewlyAdded;
            }
            set
            {
                isNodeNewlyAdded = value;
            }
        }

        /// <summary>
        /// Returns a value indicating whether this model is frozen.
        /// </summary>
        /// <value>
        ///   <c>true</c> if this instance is frozen; otherwise, <c>false</c>.
        /// </value>
        [JsonIgnore]
        public bool IsFrozen
        {
            get
            {
                RaisePropertyChanged("IsFrozenExplicitly");
                RaisePropertyChanged("CanToggleFrozen");
                return NodeModel.IsFrozen;
            }
            set
            {
                NodeModel.IsFrozen = value;
            }
        }

        /// <summary>
        /// Return a value indicating whether this node is in transient state.
        /// </summary>
        [JsonIgnore]
        public bool IsTransient
        {
            set
            {
                NodeModel.IsTransient = value;
                RaisePropertyChanged(nameof(IsTransient));
            }
            get { return NodeModel.IsTransient; }
        }

        /// <summary>
        /// Halo opacity for a node the AI Assistant placed or modified.
        /// </summary>
        internal const double AIHaloFullOpacity = 1.0;

        /// <summary>
        /// Halo opacity for a node the AI Assistant only moved. Moved nodes are deliberately the
        /// quietest: position changes are rarely what a reviewer needs to catch.
        /// </summary>
        internal const double AIHaloMovedOpacity = 0.4;

        /// <summary>
        /// Halo opacity for an error, warning, or info message on a placed or modified node.
        /// </summary>
        internal const double AIHaloAlertOpacity = 0.6;

        /// <summary>
        /// Peak strength of the AI-touched halo behind this node, from 0 (no halo) to 1: full
        /// strength when the AI Assistant placed or modified the node, 40% when it only moved it,
        /// 60% when a placed or modified node shows an error, warning, or info message, and
        /// 0 when the node has no AI change record (<see cref="NodeModel.AIChange"/>). The halo
        /// glows up to this strength and then fades out (<see cref="Dynamo.ViewModels.AIHaloGlow"/>).
        /// </summary>
        internal double AIHaloOpacity
        {
            get
            {
                var change = NodeModel?.AIChange;
                if (change == null) return 0;

                var opacity = change.Kind == AIChangeKind.Moved ? AIHaloMovedOpacity : AIHaloFullOpacity;
                if (opacity > AIHaloAlertOpacity && ShowsAlert)
                {
                    return AIHaloAlertOpacity;
                }

                return opacity;
            }
        }

        private AIHaloGlow aiHaloGlow;
        private volatile bool isAIHaloHovered;
        private bool wasSelected;
        private bool aiClearPending;

        // Guards glow replacement and hover state: an AI edit can replace the glow off the UI thread.
        private readonly object aiHaloSync = new object();

        /// <summary>
        /// The halo's current glow (DYN-11004), or null when the node has no AI change record. A glow
        /// is created when the AI Assistant touches a node that is not glowing, and its clock starts
        /// when the node comes on screen (DYN-11005). Once it has faded out
        /// (<see cref="Dynamo.ViewModels.AIHaloGlow.IsFinished"/>) only the badge remains, until the
        /// record is cleared or the node is touched again. The glow changes in place (hover,
        /// restart); each change is announced under this property's name.
        /// </summary>
        internal AIHaloGlow AIHaloGlow => aiHaloGlow;

        /// <summary>
        /// True while the mouse is over the node. Esc then clears this node's AI highlight (DYN-11005).
        /// </summary>
        internal bool IsAIHaloHovered => isAIHaloHovered;

        /// <summary>
        /// Starts a glow when the AI Assistant touches the node. A node touched again while its glow
        /// is waiting or running restarts it (DYN-11005); see <see cref="Dynamo.ViewModels.AIHaloGlow.Retouch"/>.
        /// </summary>
        private void UpdateAIHaloGlow()
        {
            var change = NodeModel?.AIChange;
            var strength = AIHaloOpacity;
            var breathes = change != null && change.Kind != AIChangeKind.Moved;
            var dispatcher = DynamoViewModel?.UIDispatcher;
            bool changed;
            AIHaloGlow dropLater = null;

            lock (aiHaloSync)
            {
                var current = aiHaloGlow;
                if (change == null)
                {
                    // A new turn clears the record inside an AI edit, then records the node again if
                    // the turn touches it. Keep a running glow until that edit is done, so it restarts
                    // instead of blinking off.
                    if (current != null && !current.IsFinished && dispatcher != null
                        && WorkspaceViewModel?.Model?.IsAIEditInProgress == true)
                    {
                        dropLater = current;
                        changed = false;
                    }
                    else
                    {
                        changed = current != null;
                        aiHaloGlow = null;
                    }
                }
                else if (current != null && !current.IsFinished)
                {
                    // Waiting, or a restart pending: the on-screen check decides what happens next.
                    current.Retouch(strength, breathes);
                    changed = true;
                }
                else
                {
                    // A new glow, including for a node touched again after its glow faded out
                    var glow = AIHaloGlow.Create(strength, breathes);
                    if (isAIHaloHovered)
                    {
                        glow.Hold();
                    }
                    aiHaloGlow = glow;
                    changed = true;
                }
            }

            if (dropLater != null)
            {
                dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => DropAIHaloGlowIfStillCleared(dropLater)));
            }

            if (!changed) return;

            RaisePropertyChanged(nameof(AIHaloGlow));
            if (change != null)
            {
                WorkspaceViewModel?.OnAIHaloGlowWaiting();
            }
        }

        private void DropAIHaloGlowIfStillCleared(AIHaloGlow glow)
        {
            lock (aiHaloSync)
            {
                if (NodeModel?.AIChange != null || !ReferenceEquals(aiHaloGlow, glow)) return;
                aiHaloGlow = null;
            }

            RaisePropertyChanged(nameof(AIHaloGlow));
        }

        /// <summary>
        /// Starts the glow's clock because the node has come on screen. Called by the workspace's
        /// on-screen check; see <see cref="Dynamo.ViewModels.WorkspaceViewModel.StartAIHaloGlowsInView"/>.
        /// </summary>
        /// <returns>True if the clock started.</returns>
        internal bool BeginAIHaloGlow(TimeSpan staggerDelay)
        {
            var glow = AIHaloGlow;
            if (glow == null || !glow.Begin(staggerDelay)) return false;

            RaisePropertyChanged(nameof(AIHaloGlow));
            return true;
        }

        /// <summary>
        /// The mouse entered or left the node. Hovering holds the glow at its current value; leaving
        /// lets it run on.
        /// </summary>
        internal void SetAIHaloHovered(bool hovered)
        {
            bool changed;
            lock (aiHaloSync)
            {
                if (isAIHaloHovered == hovered) return;
                isAIHaloHovered = hovered;

                var glow = aiHaloGlow;
                changed = glow != null && (hovered ? glow.Hold() : glow.Release());
            }

            if (changed)
            {
                RaisePropertyChanged(nameof(AIHaloGlow));
            }
        }

        /// <summary>
        /// True while the node shows an AI highlight: its halo is on screen, or it has the badge.
        /// </summary>
        internal bool HasVisibleAIHighlight => ShowAIBadge || AIHaloGlow?.IsGlowing == true;

        /// <summary>
        /// Clears the node's AI change record (Esc while hovering it), which removes its halo and
        /// badge. Never marks the workspace as unsaved, and the turn history is kept.
        /// </summary>
        /// <returns>True if the node showed an AI highlight.</returns>
        internal bool ClearAIHighlight()
        {
            if (!HasVisibleAIHighlight) return false;

            NodeModel.ClearAIChange();
            return true;
        }

        /// <summary>
        /// Clears the AI change record when a person selects the node. Selections inside an AI edit keep it.
        /// </summary>
        internal void ClearAIChangeOnSelect()
        {
            var node = NodeModel;
            if (node?.AIChange == null) return;
            if (WorkspaceViewModel?.Model?.IsAIEditInProgress == true) return;

            node.ClearAIChange();
        }

        /// <summary>
        /// Clears the AI change record if a box selection selected the node and it is still selected.
        /// </summary>
        internal void ApplyPendingAIClear()
        {
            if (!aiClearPending) return;
            aiClearPending = false;
            if (IsSelected) ClearAIChangeOnSelect();
        }

        private void RequestAIHaloCheckIfWaiting()
        {
            var glow = AIHaloGlow;
            if (glow != null && (glow.IsWaiting || glow.IsRestartPending))
            {
                WorkspaceViewModel?.OnAIHaloGlowWaiting();
            }
        }

        /// <summary>
        /// Restarts the glow of a node touched again while glowing, because it is on screen. Called by
        /// the workspace's on-screen check.
        /// </summary>
        /// <returns>True if the glow restarted.</returns>
        internal bool RestartAIHaloGlow()
        {
            var glow = AIHaloGlow;
            if (glow == null || !glow.Restart()) return false;

            RaisePropertyChanged(nameof(AIHaloGlow));
            return true;
        }

        /// <summary>
        /// Sends the glow of a node touched again while glowing back to waiting, because the node has
        /// left the screen. Called by the workspace's on-screen check.
        /// </summary>
        /// <returns>True if the glow is waiting again.</returns>
        internal bool WaitAIHaloGlowAgain()
        {
            var glow = AIHaloGlow;
            if (glow == null || !glow.WaitAgain()) return false;

            RaisePropertyChanged(nameof(AIHaloGlow));
            return true;
        }

        /// <summary>
        /// Plays the halo's glow again from the start, even if it faded out or was dismissed (DYN-11011).
        /// The new glow waits until the node is on screen, like any new glow, so nodes that come on screen
        /// together are staggered. No-op without an AI change record.
        /// </summary>
        internal void ReplayAIHaloGlow()
        {
            StartAIHaloGlowAgain(pulse: false);
        }

        /// <summary>
        /// Gives the halo one slow breath when stepping to this node (DYN-11012). No-op without an AI
        /// change record.
        /// </summary>
        internal void PulseAIHaloGlow()
        {
            StartAIHaloGlowAgain(pulse: true);
        }

        private void StartAIHaloGlowAgain(bool pulse)
        {
            var change = NodeModel?.AIChange;
            if (change == null) return;

            lock (aiHaloSync)
            {
                var glow = pulse
                    ? AIHaloGlow.CreatePulse(AIHaloOpacity)
                    : AIHaloGlow.Create(AIHaloOpacity, change.Kind != AIChangeKind.Moved);
                if (isAIHaloHovered)
                {
                    glow.Hold();
                }
                aiHaloGlow = glow;
            }

            RaisePropertyChanged(nameof(AIHaloGlow));
            WorkspaceViewModel?.OnAIHaloGlowWaiting();
        }

        /// <summary>
        /// True when the AI Assistant badge should be drawn on this node: the node was placed or
        /// modified by the Assistant. Nodes it only moved get no badge, so they stay the quietest
        /// (<see cref="NodeModel.AIChange"/>).
        /// </summary>
        internal bool ShowAIBadge
        {
            get
            {
                var change = NodeModel?.AIChange;
                return change != null && change.Kind != AIChangeKind.Moved;
            }
        }

        /// <summary>
        /// The AI Assistant badge's tooltip: "Placed by" or "Edited by Autodesk Assistant", or null
        /// when the node shows no badge (<see cref="ShowAIBadge"/>).
        /// </summary>
        internal string AIBadgeToolTip
        {
            get
            {
                switch (NodeModel?.AIChange?.Kind)
                {
                    case AIChangeKind.Placed:
                        return Wpf.Properties.Resources.AIBadgeToolTipPlaced;
                    case AIChangeKind.Modified:
                        return Wpf.Properties.Resources.AIBadgeToolTipEdited;
                    default:
                        return null;
                }
            }
        }

        /// <summary>
        /// True when "Undo this change" can put this node back as it was before the Assistant
        /// changed it, and leave the turn's other nodes as they are.
        /// </summary>
        internal bool CanUndoAIChange
        {
            get
            {
                var node = NodeModel;
                return node != null
                    && WorkspaceViewModel.Model.GetAINodeUndoAvailability(node.GUID) == AIUndoAvailability.Available;
            }
        }

        /// <summary>
        /// Tooltip for "Undo this change": what the button does, or why it is disabled.
        /// </summary>
        internal string UndoAIChangeToolTip
        {
            get
            {
                var node = NodeModel;
                if (node == null) return Wpf.Properties.Resources.AIChangePopoverUndoUnavailable;

                switch (WorkspaceViewModel.Model.GetAINodeUndoAvailability(node.GUID))
                {
                    case AIUndoAvailability.Available:
                        return Wpf.Properties.Resources.AIChangePopoverUndoToolTip;
                    case AIUndoAvailability.DependsOnOtherChanges:
                        return Wpf.Properties.Resources.AIChangePopoverUndoUseUndoAll;
                    case AIUndoAvailability.AssistantWorking:
                        return Wpf.Properties.Resources.AIChangeSummaryChipUndoAllWorking;
                    default:
                        return Wpf.Properties.Resources.AIChangePopoverUndoUnavailable;
                }
            }
        }

        /// <summary>
        /// Puts this node back as it was before the Assistant changed it. The turn's other nodes
        /// stay.
        /// </summary>
        internal void UndoAIChange()
        {
            var node = NodeModel;
            if (node == null || !CanUndoAIChange) return;

            WorkspaceViewModel.Model.UndoAINodeChange(node.GUID);
        }

        /// <summary>
        /// The changed input to review after the given one: the next input the same AI Assistant turn
        /// changed on this node, then on the turn's other nodes in the order it first touched them,
        /// wrapping around. Null if the given input is the turn's only changed input.
        /// </summary>
        /// <param name="current">The changed input being reviewed, on this node.</param>
        internal InPortViewModel GetNextAIChangedInput(InPortViewModel current)
        {
            var turnId = NodeModel?.AIChange?.TurnId;
            var turn = turnId == null ? null : WorkspaceViewModel.Model.GetAITurnSummary(turnId);
            if (turn == null) return null;

            var changedInputs = new List<InPortViewModel>();
            foreach (var nodeId in turn.NodeIds)
            {
                var nodeViewModel = WorkspaceViewModel.Nodes.FirstOrDefault(n => n.NodeModel.GUID == nodeId);

                // Skip nodes a person or a later turn has since taken over
                var change = nodeViewModel?.NodeModel.AIChange;
                if (change == null || !string.Equals(change.TurnId, turnId, StringComparison.Ordinal)) continue;

                changedInputs.AddRange(nodeViewModel.InPorts.OfType<InPortViewModel>().Where(p => p.AIInputChange != null));
            }

            var index = changedInputs.IndexOf(current);
            if (index < 0 || changedInputs.Count < 2) return null;

            return changedInputs[(index + 1) % changedInputs.Count];
        }

        /// <summary>
        /// Moves the review on to the next changed input (<see cref="GetNextAIChangedInput"/>):
        /// selects and centres its node and opens that input's change popover.
        /// </summary>
        /// <param name="current">The changed input being reviewed, on this node.</param>
        internal void ShowNextAIChange(InPortViewModel current)
        {
            var next = GetNextAIChangedInput(current);
            if (next == null) return;

            if (next.NodeViewModel != this)
            {
                // Moving the review along is not a person picking the node, so selecting it must not
                // clear the AI change being reviewed (see ClearAIChangeOnSelect)
                using (WorkspaceViewModel.Model.BeginAIEdit())
                {
                    WorkspaceViewModel.FocusNodeCommand.Execute(next.NodeViewModel.NodeModel.GUID.ToString());
                }
            }

            next.ShowAIChange();
        }

        /// <summary>
        /// True when the node shows an error, warning, or info message.
        /// Preview off does not count, and it does not dim the halo.
        /// </summary>
        private bool ShowsAlert => ErrorBubble != null && ErrorBubble.DoesNodeDisplayMessages;

        /// <summary>
        /// A flag indicating whether the node is set to freeze by the user.
        /// </summary>
        /// <value>
        ///  Returns true if the node has been frozen explicitly by the user, otherwise false.
        /// </value>  
        [JsonProperty("Excluded", Order = 5)]
        public bool IsFrozenExplicitly
        {
            get
            {
                //if the node is freeze by the user, then always
                //check the Freeze property     
                if (this.NodeLogic.isFrozenExplicitly)
                {
                    return true;
                }

                return false;
            }
        }
        [Experimental("NVM_ISEXPERIMENTAL_GLPYH")]
        [JsonIgnore]
        public bool IsExperimental
        {
            get
            {
                return NodeModel.IsExperimental && (DynamoModel.FeatureFlags?.CheckFeatureFlag("experimentalGlyphIsVisible", false) ?? false);
            }
        }
            
        /// <summary>
        /// A flag indicating whether the underlying NodeModel's IsFrozen property can be toggled.      
        /// </summary>
        /// <value>
        ///  This will return false if this node is not the root of the freeze operation, otherwise it will return 
        ///  true.
        /// </value>
        [JsonIgnore]
        public bool CanToggleFrozen
        {
            get
            {
                return !NodeModel.IsAnyUpstreamFrozen();
            }
        }

        /// <summary>
        ///     Returns or set the X position of the Node.
        /// </summary>
        [JsonProperty(Order = 7)]
        public double X
        {
            get { return NodeModel.X; }
            set
            {
                NodeModel.X = value;
            }
        }

        /// <summary>
        ///     Returns or set the Y position of the Node.
        /// </summary>
        [JsonProperty(Order = 8)]
        public double Y
        {
            get { return NodeModel.Y; }
            set
            {
                NodeModel.Y = value;
            }
        }

        [JsonIgnore]
        public ImageSource ImageSource
        {
            get => imageSource;
            set
            {
                imageSource = value;
                RaisePropertyChanged(nameof(ImageSource));
            }
        }

        [JsonIgnore]
        public string ImgGlyphOneSource
        {
            get => imgGlyphOneSource;
            set
            {
                imgGlyphOneSource = value;
                RaisePropertyChanged(nameof(ImgGlyphOneSource));
            }
        }

        [JsonIgnore]
        public string ImgGlyphTwoSource
        {
            get => imgGlyphTwoSource;
            set
            {
                imgGlyphTwoSource = value;
                RaisePropertyChanged(nameof(ImgGlyphTwoSource));
            }
        }

        [JsonIgnore]
        public string ImgGlyphThreeSource
        {
            get => imgGlyphThreeSource;
            set
            {
                imgGlyphThreeSource = value;
                RaisePropertyChanged(nameof(ImgGlyphThreeSource));
            }
        }

        internal double ActualHeight { get; set; }
        internal double ActualWidth { get; set; }

        /// <summary>
        /// Node description defined by the user.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string UserDescription
        {
            get { return NodeModel.UserDescription; }
            set { NodeModel.UserDescription = value; }
        }

        public override bool IsCollapsed
        {
            get => base.IsCollapsed;
            set
            {
                base.IsCollapsed = value;
                if (!value) RequestAIHaloCheckIfWaiting();
                if (ErrorBubble == null) return;
                ErrorBubble.IsCollapsed = value;
                RaisePropertyChanged(nameof(NodeWarningBarVisible));
            }
        }

        /// <summary>
        /// Used as a flag to indicate to associated connectors what ZIndex to be drawn at.
        /// </summary>
        [JsonIgnore]
        public bool IsNodeInCollapsedGroup
        {
            get => isNodeInCollapsedGroup;
            set
            {
                isNodeInCollapsedGroup = value;
                RaisePropertyChanged(nameof(IsNodeInCollapsedGroup));
            }
        }

        /// <summary>
        /// A collection of error/warning/info messages, dismissed via a sub-menu in the node Context Menu.
        /// </summary>
        [JsonIgnore]
        public ObservableCollection<string> DismissedAlerts => nodeLogic.DismissedAlerts;


        internal bool IsWatchNode
        {
            get => OriginalName.Contains(WatchNodeName);
        }
        #endregion

        #region events

        internal event NodeClusterAutoCompletePopupEventHandler RequestClusterAutoCompletePopupPlacementTarget;
        internal event NodeAutoCompletePopupEventHandler RequestAutoCompletePopupPlacementTarget;
        internal event PortContextMenuPopupEventHandler RequestPortContextMenuPopupPlacementTarget;

        internal void OnRequestAutoCompletePopupPlacementTarget(Window window, PortModel portModel, double spacing)
        {
            RequestAutoCompletePopupPlacementTarget?.Invoke(window, portModel, spacing);
        }

        internal void OnClusterRequestAutoCompletePopupPlacementTarget(Window window, double spacing)
        {
            RequestClusterAutoCompletePopupPlacementTarget?.Invoke(window, spacing);
        }

        public void OnRequestPortContextMenuPlacementTarget(Popup popup)
        {
            RequestPortContextMenuPopupPlacementTarget?.Invoke(popup);
        }

        public event NodeDialogEventHandler RequestShowNodeHelp;
        public virtual void OnRequestShowNodeHelp(Object sender, NodeDialogEventArgs e)
        {
            if (RequestShowNodeHelp != null)
            {
                RequestShowNodeHelp(this, e);
            }
        }

        public event NodeDialogEventHandler RequestShowNodeRename;
        public virtual void OnRequestShowNodeRename(Object sender, NodeDialogEventArgs e)
        {
            if (RequestShowNodeRename != null)
            {
                RequestShowNodeRename(this, e);
            }
        }

        public event EventHandler RequestsSelection;
        public virtual void OnRequestsSelection(Object sender, EventArgs e)
        {
            if (RequestsSelection != null)
            {
                RequestsSelection(this, e);
            }
        }

        /// <summary>
        /// Event to determine when Node is selected
        /// </summary>
        internal event EventHandler Selected;
        internal void OnSelected(object sender, EventArgs e)
        {
            Selected?.Invoke(this, e);
        }

        /// <summary>
        /// Event to determine when Node is removed
        /// </summary>
        internal event EventHandler Removed;
        internal void OnRemoved(object sender, EventArgs e)
        {
            Removed?.Invoke(this, e);
        }

        #endregion

        #region constructors

        /// <summary>
        /// Constructor
        /// </summary>
        /// <param name="workspaceViewModel"></param>
        /// <param name="logic"></param>
        public NodeViewModel(WorkspaceViewModel workspaceViewModel, NodeModel logic)
        {
            WorkspaceViewModel = workspaceViewModel;
            DynamoViewModel = workspaceViewModel.DynamoViewModel;

            nodeLogic = logic;
            previewPinned = logic.PreviewPinned;
            wasSelected = logic.IsSelected;

            //respond to collection changed events to add
            //and remove port model views
            logic.InPorts.CollectionChanged += inports_collectionChanged;
            logic.OutPorts.CollectionChanged += outports_collectionChanged;

            logic.PropertyChanged += logic_PropertyChanged;
            logic.Infos.CollectionChanged += Infos_CollectionChanged;

            DynamoViewModel.Model.PropertyChanged += Model_PropertyChanged;
            DynamoViewModel.Model.DebugSettings.PropertyChanged += DebugSettings_PropertyChanged;

            //Do a one time setup of the initial ports on the node
            //we can not do this automatically because this constructor
            //is called after the node's constructor where the ports
            //are initially registered
            SetupInitialPortViewModels();

            if (IsDebugBuild)
            {
                DynamoViewModel.EngineController.AstBuilt += EngineController_AstBuilt;
            }

            ShowExecutionPreview = workspaceViewModel.DynamoViewModel.ShowRunPreview;
            IsNodeAddedRecently = true;
            DynamoSelection.Instance.Selection.CollectionChanged += SelectionOnCollectionChanged;
            ZIndex = ++StaticZIndex;
            ++NoteViewModel.StaticZIndex;

            if (workspaceViewModel.InCanvasSearchViewModel != null && workspaceViewModel.InCanvasSearchViewModel.TryGetNodeIcon(this, out ImageSource imgSource))
            {
                ImageSource = imgSource;
            }
            logic.NodeMessagesClearing += Logic_NodeMessagesClearing;
            logic.NodeInfoMessagesClearing += Logic_NodeInfoMessagesClearing;
            logic.NodeWarningMessagesClearing += Logic_NodeWarningMessagesClearing;

            logic_PropertyChanged(this, new PropertyChangedEventArgs(nameof(IsVisible)));
            UpdateBubbleContent();
            UpdateAIHaloGlow();
        }

        private void Infos_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            UpdateBubbleContent();
        }


        /// <summary>
        /// Updates whether the Warning Bar is visible or not and whether the node's
        /// Frozen/Info/Warning/Error overlay is displaying.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void UpdateOverlays(object sender, EventArgs e)
        {
            RaisePropertyChanged(nameof(NodeWarningBarVisible));
            RaisePropertyChanged(nameof(NodeOverlayVisible));
            RaisePropertyChanged(nameof(NodeOverlayColor));
        }
        
        /// <summary>
        /// Clears the existing messages on a node before it executes and re-evalutes its warnings/errors. 
        /// </summary>
        /// <param name="obj"></param>
        private void Logic_NodeMessagesClearing(NodeModel obj)
        {
            // Because errors are evaluated before the graph/node executes, we need to ensure 
            // errors aren't being dismissed when the graph runs.
            // Persistent warnings should also not be dismissed when a graph runs as they can include:
            // 1. Compile-time warnings in CBNs
            // 2. Obsolete nodes with warnings
            // 3. Dummy or unresolved nodes
            if (nodeLogic.State == ElementState.Error || nodeLogic.State == ElementState.PersistentWarning) return;

            // For certain nodes without ErrorBubble in place, handle color overlay specifically
            if (ErrorBubble == null)
            {
                HandleColorOverlayChange();
                return;
            }

            if (DynamoViewModel.UIDispatcher != null)
            {
                DynamoViewModel.UIDispatcher.Invoke(() =>
                {
                    ErrorBubble.NodeMessages.Clear();
                });
            }
            else
            {
                ErrorBubble.NodeMessages.Clear();
            }
        }

        /// <summary>
        /// Clears the existing messages on a node before it executes and re-evalutes its warnings/errors. 
        /// </summary>
        /// <param name="obj"></param>
        private void Logic_NodeInfoMessagesClearing(NodeModel obj)
        {
            // Do not clear persistent info
            if (ErrorBubble == null || nodeLogic.State == ElementState.PersistentInfo) return;

            var itemsToRemove = ErrorBubble.NodeMessages.Where(x => x.Style == InfoBubbleViewModel.Style.Info).ToList();

            if (DynamoViewModel.UIDispatcher != null)
            {
                DynamoViewModel.UIDispatcher.Invoke(() =>
                {
                    foreach (var itemToRemove in itemsToRemove)
                    {
                        ErrorBubble.NodeMessages.Remove(itemToRemove);
                    }
                });
            }
            else
            {
                foreach (var itemToRemove in itemsToRemove)
                {
                    ErrorBubble.NodeMessages.Remove(itemToRemove);
                }
            }
        }

        /// <summary>
        /// Clears only warning messages from the node's info bubble, preserving any existing info messages.
        /// </summary>
        /// <param name="obj"></param>
        private void Logic_NodeWarningMessagesClearing(NodeModel obj)
        {
            if (ErrorBubble == null) return;

            var warningsToRemove = ErrorBubble.NodeMessages.Where(x => x.Style == InfoBubbleViewModel.Style.Warning).ToList();

            if (DynamoViewModel.UIDispatcher != null)
            {
                DynamoViewModel.UIDispatcher.Invoke(() =>
                {
                    foreach (var itemToRemove in warningsToRemove)
                    {
                        ErrorBubble.NodeMessages.Remove(itemToRemove);
                    }
                });
            }
            else
            {
                foreach (var itemToRemove in warningsToRemove)
                {
                    ErrorBubble.NodeMessages.Remove(itemToRemove);
                }
            }
            return;
        }

        private void DismissedNodeMessages_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (!(sender is ObservableCollection<InfoBubbleDataPacket> observableCollection)) return;

            DismissedAlerts.Clear();

            foreach (InfoBubbleDataPacket infoBubbleDataPacket in observableCollection)
            {
                DismissedAlerts.Add(infoBubbleDataPacket.Message);
            }
            
            RaisePropertyChanged(nameof(DismissedAlerts));
            RaisePropertyChanged(nameof(NumberOfDismissedAlerts));

            UpdateModelDismissedAlertsCount();
        }

        /// <summary>
        /// Calls an update for the DismissedAlertCount inside the NodeModel to push PropertyChanged fire
        /// </summary>
        private void UpdateModelDismissedAlertsCount()
        {
            if (DismissedAlerts != null)
            {
                nodeLogic.DismissedAlertsCount = DismissedAlerts.Count;
            }
        }

        /// <summary>
        /// Dispose function
        /// </summary>
        public override void Dispose()
        {
            NodeModel.PropertyChanged -= logic_PropertyChanged;
            NodeModel.InPorts.CollectionChanged -= inports_collectionChanged;
            NodeModel.OutPorts.CollectionChanged -= outports_collectionChanged;
            NodeModel.Infos.CollectionChanged -= Infos_CollectionChanged;

            DynamoViewModel.Model.PropertyChanged -= Model_PropertyChanged;
            DynamoViewModel.Model.DebugSettings.PropertyChanged -= DebugSettings_PropertyChanged;
            if (IsDebugBuild)
            {
                DynamoViewModel.EngineController.AstBuilt -= EngineController_AstBuilt;
            }

            foreach (var p in InPorts)
            {
                p.Dispose();
            }

            foreach (var p in OutPorts)
            {
                p.Dispose();
            }

            NodeModel.NodeMessagesClearing -= Logic_NodeMessagesClearing;
            NodeModel.NodeInfoMessagesClearing -= Logic_NodeInfoMessagesClearing;
            NodeModel.NodeWarningMessagesClearing -= Logic_NodeWarningMessagesClearing;

            if (ErrorBubble != null) DisposeErrorBubble();
            ErrorBubble = null;

            DynamoSelection.Instance.Selection.CollectionChanged -= SelectionOnCollectionChanged;
            delayDocumentBrowserRefresh?.Dispose();
            delayDocumentBrowserRefresh = null;
            base.Dispose();
        }

        public NodeViewModel(WorkspaceViewModel workspaceViewModel, NodeModel logic, Size preferredSize)
            : this(workspaceViewModel, logic)
        {
            // preferredSize is set when a node needs to have a fixed size
            PreferredSize = preferredSize;
        }

        private void SelectionOnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            CreateGroupCommand.RaiseCanExecuteChanged();
            AddToGroupCommand.RaiseCanExecuteChanged();
            UngroupCommand.RaiseCanExecuteChanged();
            ToggleIsFrozenCommand.RaiseCanExecuteChanged();
            RaisePropertyChanged("IsFrozenExplicitly");
            RaisePropertyChanged("CanToggleFrozen");
        }

        void DebugSettings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "ShowDebugASTs")
            {
                RaisePropertyChanged("ShowDebugASTs");
            }
        }

        /// <summary>
        /// Handler for the EngineController's AstBuilt event.
        /// Formats a string of AST for preview on the node.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void EngineController_AstBuilt(object sender, CompiledEventArgs e)
        {
            if (e.NodeId == nodeLogic.GUID)
            {
                var sb = new StringBuilder();
                sb.AppendLine(string.Format("{0} AST:", e.NodeId));

                foreach (var assocNode in e.AstNodes)
                {
                    var pretty = assocNode.ToString();

                    //shorten the guids
                    var strRegex = @"([0-9a-f-]{32}).*?";
                    var myRegex = new Regex(strRegex, RegexOptions.None);
                    string strTargetString = assocNode.ToString();

                    foreach (Match myMatch in myRegex.Matches(strTargetString))
                    {
                        if (myMatch.Success)
                        {
                            pretty = pretty.Replace(myMatch.Value, "..." + myMatch.Value.Substring(myMatch.Value.Length - 7));
                        }
                    }
                    sb.AppendLine(pretty);
                }

                ASTText = sb.ToString();
            }
        }

        #endregion

        /// <summary>
        /// Do a one setup of the ports 
        /// </summary>
        private void SetupInitialPortViewModels()
        {
            foreach (var item in nodeLogic.InPorts)
            {
                PortViewModel inportViewModel = SubscribeInPortEvents(item);
                InPorts.Add(inportViewModel);
            }

            foreach (var item in nodeLogic.OutPorts)
            {
                PortViewModel outportViewModel = SubscribeOutPortEvents(item);
                OutPorts.Add(outportViewModel);
            }
        }


        /// <summary>
        /// Respond to property changes on the Dynamo model
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void Model_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case "CurrentWorkspace":
                    RaisePropertyChanged("NodeVisibility");
                    break;
            }
        }

        /// <summary>
        /// Respond to property changes on the node model.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void logic_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case "Name":
                    RaisePropertyChanged("Name");
                    break;
                case "X":
                    RaisePropertyChanged("Left");
                    UpdateErrorBubblePosition();
                    RequestAIHaloCheckIfWaiting();
                    break;
                case "Y":
                    RaisePropertyChanged("Top");
                    UpdateErrorBubblePosition();
                    RequestAIHaloCheckIfWaiting();
                    break;
                case "InteractionEnabled":
                    RaisePropertyChanged("IsInteractionEnabled");
                    break;
                case "IsSelected":
                    RaisePropertyChanged("IsSelected");
                    RaisePropertyChanged("PreviewState");
                    if (IsSelected)
                    {
                        delayDocumentBrowserRefresh?.Debounce(delayDocumentBrowserRefreshTime, HandleDocumentationBrowserRefresh);
                        // IsSelected notifies even when unchanged, e.g. Arrange reselecting the selection
                        if (!wasSelected)
                        {
                            // The box can still move off the node, so wait until it is released
                            if (WorkspaceViewModel?.IsBoxSelecting == true) aiClearPending = true;
                            else ClearAIChangeOnSelect();
                        }
                    }
                    else
                    {
                        delayDocumentBrowserRefresh?.Cancel();
                        aiClearPending = false;
                    }
                    wasSelected = IsSelected;
                    break;
                case "State":
                    RaisePropertyChanged("State");
                    HandleColorOverlayChange();
                    RaisePropertyChanged(nameof(NodeWarningBarVisible));
                    UpdateAIHaloGlow();
                    RaisePropertyChanged(nameof(AIHaloOpacity));
                    break;
                case "ArgumentLacing":
                    RaisePropertyChanged("ArgumentLacing");
                    break;
                case "IsVisible":
                    RaisePropertyChanged("IsVisible");
                    HandleColorOverlayChange();
                    RaisePropertyChanged(nameof(NodeWarningBarVisible));
                    break;
                case "Width":
                    RaisePropertyChanged("Width");
                    UpdateErrorBubbleWidth();
                    UpdateErrorBubblePosition();
                    RequestAIHaloCheckIfWaiting();
                    break;
                case "Height":
                    RaisePropertyChanged("Height");
                    UpdateErrorBubblePosition();
                    RequestAIHaloCheckIfWaiting();
                    break;
                case nameof(NodeModel.DisplayLabels):
                    RaisePropertyChanged(nameof(IsDisplayingLabels));
                    break;
                case nameof(NodeModel.IsSetAsInput):
                    RaisePropertyChanged(nameof(IsSetAsInput));
                    break;
                case nameof(NodeModel.IsSetAsOutput):
                    RaisePropertyChanged(nameof(IsSetAsOutput));
                    break;
                case "Position":
                    UpdateErrorBubblePosition();
                    RequestAIHaloCheckIfWaiting();
                    break;
                case "ForceReExecuteOfNode":
                    RaisePropertyChanged("WillForceReExecuteOfNode");
                    break;
                case "CanUpdatePeriodically":
                    RaisePropertyChanged("EnablePeriodicUpdate");
                    RaisePropertyChanged("PeriodicUpdateVisibility");
                    break;
                case "IsFrozen":
                    RaiseFrozenPropertyChanged();
                    HandleColorOverlayChange();
                    RaisePropertyChanged(nameof(NodeOverlayVisible));
                    break;
                case "IsTransient":
                    HandleColorOverlayChange();
                    break;
                case nameof(NodeModel.AIChange):
                    UpdateAIHaloGlow();
                    RaisePropertyChanged(nameof(ShowAIBadge));
                    RaisePropertyChanged(nameof(AIBadgeToolTip));
                    HandleColorOverlayChange();
                    break;
            }
        }

        /// <summary>
        /// Respond to property changes on the error bubble.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void ErrorBubble_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(ErrorBubble.DoesNodeDisplayMessages):
                    HandleColorOverlayChange();
                    RaisePropertyChanged(nameof(NodeWarningBarVisible));
                    UpdateAIHaloGlow();
                    RaisePropertyChanged(nameof(AIHaloOpacity));
                    break;
            }
        }

        /// <summary>
        /// A single method that handles all color-related overrides
        /// The following events trigger color update:
        /// Error, Warning, Frozen, PreviewOff, Info 
        /// </summary>
        private void HandleColorOverlayChange()
        {
            WarningBarColor = GetWarningColor();
            NodeOverlayColor = GetBorderColor();
        }
        /// <summary>
        /// DYN-9600: Automatically synchronize the Documentation Browser to the currently selected node to reduce clicks
        /// Implementation Scope (When the Node Help Documentation Browser is open and visible):
        /// - When Single node selected: Change and display that new selected node’s help content automatically.
        /// - When Multiple nodes or a group selected: Do not change content; retain the last viewed help
        /// - No selection: Retain the last viewed help.
        /// - If a selected node is deleted or becomes invalid, retain last help and clear pause state if needed.
        ///  </summary>
        private void HandleDocumentationBrowserRefresh()
        {
            if (DynamoViewModel.PreferenceSettings.IsAutoSyncDocumentBrowser)
            {
                TabItem tabitem = DynamoViewModel.SideBarTabItems.OfType<TabItem>()
                    .SingleOrDefault(n => n.Content.GetType().Name.Equals("DocumentationBrowserView", StringComparison.OrdinalIgnoreCase));
                if (tabitem != null &&
                    DynamoSelection.Instance.Selection.Count == 1)
                {
                    RequestShowNodeHelp?.Invoke(this, new NodeDialogEventArgs(this.nodeLogic));
                }
            }
        }
        /// <summary>
        /// Updates the width of the node's Warning/Error bubbles, in case the width of the node changes.
        /// </summary>
        private void UpdateErrorBubbleWidth()
        {
            ErrorBubble.BubbleWidth = NodeModel.Width;
        }

        /// <summary>
        /// Creates a new ErrorBubble and assigns it to the ErrorBubble property.
        /// </summary>
        private void BuildErrorBubble()
        {
            if (ErrorBubble == null)
            {
                ErrorBubble = new InfoBubbleViewModel(this)
                {
                    IsCollapsed = this.IsCollapsed,
                    // The Error bubble sits above the node in ZIndex. Since pinned notes sit above
                    // the node as well and the ErrorBubble needs to display on top of these, the
                    // ErrorBubble's ZIndex should be the node's ZIndex + 2.
                    ZIndex = ZIndex + 2
                };

                // All subscriptions inside the null guard to prevent double-subscription
                // if BuildErrorBubble is ever called when ErrorBubble already exists.
                ErrorBubble.NodeInfoToDisplay.CollectionChanged += UpdateOverlays;
                ErrorBubble.NodeWarningsToDisplay.CollectionChanged += UpdateOverlays;
                ErrorBubble.NodeErrorsToDisplay.CollectionChanged += UpdateOverlays;
                ErrorBubble.PropertyChanged += ErrorBubble_PropertyChanged;
                ErrorBubble.DismissedMessages.CollectionChanged += DismissedNodeMessages_CollectionChanged;
            }

            if (DynamoViewModel.UIDispatcher != null)
            {
                DynamoViewModel.UIDispatcher.Invoke(() =>
                {
                    if (!WorkspaceViewModel.Errors.Contains(ErrorBubble))
                        WorkspaceViewModel.Errors.Add(ErrorBubble);
                });
            }
        }

        // These colors are duplicated from the DynamoColorsAndBrushesDictionary as it is not assumed that the xaml will be loaded before setting the color
        private static SolidColorBrush errorColor = (SolidColorBrush)(new BrushConverter().ConvertFrom("#EB5555"));
        private static SolidColorBrush warningColor = (SolidColorBrush)(new BrushConverter().ConvertFrom("#FAA21B"));
        private static SolidColorBrush infoColor = (SolidColorBrush)(new BrushConverter().ConvertFrom("#6AC0E7"));
        private static SolidColorBrush noPreviewColor = (SolidColorBrush)(new BrushConverter().ConvertFrom("#BBBBBB"));
        private static SolidColorBrush nodeCustomColor = (SolidColorBrush)(new BrushConverter().ConvertFrom("#32BCAD"));
        private static SolidColorBrush nodePreviewGeometryColor = (SolidColorBrush)(new BrushConverter().ConvertFrom("#BBBBBB"));
        private static SolidColorBrush nodeFrozenOverlayColor = (SolidColorBrush)(new BrushConverter().ConvertFrom("#BCD3EE"));
        private static SolidColorBrush nodeTransientOverlayColor = (SolidColorBrush)(new BrushConverter().ConvertFrom("#D5BCF7"));
        private static SolidColorBrush nodeInfoColor = (SolidColorBrush)(new BrushConverter().ConvertFrom("#6AC0E7"));        

        /// <summary>
        /// Sets the color of the warning bar, which informs the user that the node is in
        /// either an error or a warning state.
        /// </summary>
        /// <returns></returns>
        internal SolidColorBrush GetWarningColor()
        {
            if (nodeLogic.IsInErrorState)
            {
                return errorColor;
            }

            if (NodeModel.State == ElementState.Warning || NodeModel.State == ElementState.PersistentWarning)
            {
                //Handle the case where the user has dismissed the warning and no warnings are showing.
                if (ErrorBubble != null && !ErrorBubble.DoesNodeDisplayMessages)
                {
                    return noPreviewColor;
                }

                return warningColor;
            }

            if (NodeModel.State == ElementState.Info || NodeModel.State == ElementState.PersistentInfo)
            {
                return infoColor;
            }

            return noPreviewColor;
        }
        /// <summary>
        /// Determines the color of the overlay border based on the
        /// state of the node. Priorities apply in order of appearance in if/else statement.
        /// Applicable if zoom is smaller than 60% (State 2)
        /// TODO: Can be done with switch case statement if we refactor node view states
        /// </summary>
        /// <returns></returns>
        internal SolidColorBrush GetBorderColor()
        {
            SolidColorBrush result = null;

            /*
                Priorities seem to be:
                Error > Warning > Info ; Frozen > Package > Preview > None
                Pass through all possible states in reverse order 
                to assign icon values for each possible scenario
            */

            ResetColorGlyphs();

            if (this.NodeModel == null) return result;

            if (!this.IsVisible)
            {
                result = nodePreviewGeometryColor;
                if (result != null)
                {
                    ImgGlyphOneSource = previewGeometryGlyph;
                } 
            }

            if (this.NodeModel.IsCustomFunction || !string.IsNullOrEmpty(this.PackageName))
            {
                result = nodeCustomColor;
                if(result != null)
                {   
                    if (ImgGlyphOneSource == null)
                    {
                        ImgGlyphOneSource = packageGlyph;
                    }
                    else
                    {
                        ImgGlyphOneSource = packageGlyph;
                        ImgGlyphTwoSource = previewGeometryGlyph;
                    }
                }
            }

            if (this.IsFrozen)
            {
                result = nodeFrozenOverlayColor;
                if (result != null)
                {
                    if (ImgGlyphOneSource == null)
                    {
                        ImgGlyphOneSource = frozenGlyph;
                    }   
                    else
                    {
                        ImgGlyphOneSource = frozenGlyph;
                        ImgGlyphTwoSource = previewGeometryGlyph;
                    }
                }
            }

            if (this.IsTransient)
            {
                result = nodeTransientOverlayColor;
                if (result != null)
                {
                    if (ImgGlyphOneSource == null)
                    {
                        ImgGlyphOneSource = previewClusterGlyph;
                    }
                    else
                    {
                        ImgGlyphOneSource = previewClusterGlyph;
                        ImgGlyphTwoSource = previewGeometryGlyph;
                    }
                }
            }

            if (NodeModel.State == ElementState.Info || NodeModel.State == ElementState.PersistentInfo)
            {
                result = nodeInfoColor;
                if (result != null)
                {
                    if (ImgGlyphTwoSource == null)
                    {
                        ImgGlyphTwoSource = infoGlyph;
                    }
                    else
                    {
                        ImgGlyphThreeSource = infoGlyph;
                    }
                }
            }

            if (NodeModel.State == ElementState.Warning || NodeModel.State == ElementState.PersistentWarning)
            {
                result = warningColor;
                if (ImgGlyphTwoSource == null)
                {
                    ImgGlyphTwoSource = warningGlyph;
                }
                else
                {
                    ImgGlyphThreeSource = warningGlyph;
                }
            }
            if (NodeModel.State == ElementState.Error)
            {
                result = errorColor;
                if (ImgGlyphTwoSource == null)
                {
                    ImgGlyphTwoSource = errorGlyph;
                }
                else
                {
                    ImgGlyphThreeSource = errorGlyph;
                }
            }

            // AI marker (DYN-11010): last in priority, bottom row only, dropped when the row is full
            if (ShowAIBadge)
            {
                if (ImgGlyphOneSource == null)
                {
                    ImgGlyphOneSource = aiGlyph;
                }
                else if (ImgGlyphTwoSource == null)
                {
                    ImgGlyphTwoSource = aiGlyph;
                }
            }

            return result;
        }
        private void ResetColorGlyphs()
        {
            ImgGlyphOneSource = null;
            ImgGlyphTwoSource = null;
            ImgGlyphThreeSource = null;
        }

        /// <summary>
        /// Disposes the ErrorBubble when it's no longer needed.
        /// </summary>
        private void DisposeErrorBubble()
        {
            if (ErrorBubble == null) return;
            ErrorBubble.DismissedMessages.CollectionChanged -= DismissedNodeMessages_CollectionChanged;

            if (DynamoViewModel.UIDispatcher != null)
            {
                DynamoViewModel.UIDispatcher.Invoke(() =>
                {
                    ErrorBubble.NodeMessages.Clear();
                });
            }

            ErrorBubble.NodeInfoToDisplay.CollectionChanged -= UpdateOverlays;
            ErrorBubble.NodeWarningsToDisplay.CollectionChanged -= UpdateOverlays;
            ErrorBubble.NodeErrorsToDisplay.CollectionChanged -= UpdateOverlays;
            ErrorBubble.PropertyChanged -= ErrorBubble_PropertyChanged;

            ErrorBubble.Dispose();
        }

        public void UpdateBubbleContent()
        {
            if (NodeModel.BlockInfoBubbleUpdates)
            {
                return;
            }

            if (DynamoViewModel == null)
            {
                return;
            }

            bool hasErrorOrWarning = NodeModel.IsInErrorState || NodeModel.State == ElementState.Warning; 
            bool isNodeStateInfo = NodeModel.State == ElementState.Info || NodeModel.State == ElementState.PersistentInfo;

            // Persistent warnings should continue to be displayed even if nodes are not involved in an execution as they can include:
            // 1. Compile-time warnings in CBNs
            // 2. Obsolete nodes with warnings
            // 3. Dummy or unresolved nodes
            if (NodeModel.State != ElementState.PersistentWarning && !NodeModel.IsInErrorState && !isNodeStateInfo)
            {
                if (!NodeModel.WasInvolvedInExecution || !hasErrorOrWarning) return;
            }

            if (NodeModel.Infos.Count == 0) return;

            if (ErrorBubble == null) BuildErrorBubble();

            if (!WorkspaceViewModel.Errors.Contains(ErrorBubble)) return;

            var topLeft = new Point(NodeModel.X, NodeModel.Y);
            var botRight = new Point(NodeModel.X + NodeModel.Width, NodeModel.Y + NodeModel.Height);

            const InfoBubbleViewModel.Direction connectingDirection = InfoBubbleViewModel.Direction.Bottom;
            var packets = new List<InfoBubbleDataPacket>(NodeModel.Infos.Count);

            InfoBubbleViewModel.Style style = InfoBubbleViewModel.Style.None;
            int styleRank = int.MaxValue;

            foreach (var info in NodeModel.Infos)
            {
                var infoStyle = info.State == ElementState.Error ? InfoBubbleViewModel.Style.Error : InfoBubbleViewModel.Style.Warning;
                infoStyle = info.State == ElementState.Info || info.State == ElementState.PersistentInfo? InfoBubbleViewModel.Style.Info : infoStyle;

                // Set the info bubble style based on the heirarchy of node messages style. 1) Error 2) Warning 3) Info.
                if (infoStyle == InfoBubbleViewModel.Style.Info && styleRank > 3)
                {
                    style = InfoBubbleViewModel.Style.Info;
                    styleRank = 3;
                }
                
                if (infoStyle == InfoBubbleViewModel.Style.Warning && styleRank > 2)
                {
                    style = InfoBubbleViewModel.Style.Warning;
                    styleRank = 2;
                }

                if (infoStyle == InfoBubbleViewModel.Style.Error)
                {
                    style = InfoBubbleViewModel.Style.Error;
                    styleRank = 1;
                }

                var data = new InfoBubbleDataPacket(infoStyle, topLeft, botRight, info.Message, connectingDirection);
                packets.Add(data);
            }

            ErrorBubble.InfoBubbleStyle = style;

            // Batch updates to avoid O(n²) cascade: each NodeMessages.Add() triggers
            // RefreshNodeInformationalStateDisplay() which clears/rebuilds 3 display collections.
            // By batching, we do one refresh at the end instead of N refreshes.
            // NOTE: We use incremental Contains+Add (not Clear+rebuild) because messages
            // accumulate across multiple UpdateBubbleContent() calls (e.g., build errors
            // followed by runtime warnings). ClearTransientWarningsAndErrors() may remove
            // earlier entries from Infos between calls, but they must persist in NodeMessages.
            void UpdateMessages()
            {
                ErrorBubble.BeginBatchUpdate();
                try
                {
                    foreach (var data in packets)
                    {
                        if (!ErrorBubble.NodeMessages.Contains(data))
                        {
                            ErrorBubble.NodeMessages.Add(data);
                        }
                    }
                }
                finally
                {
                    ErrorBubble.EndBatchUpdate();
                }
                HandleColorOverlayChange();
            }

            if (DynamoViewModel.UIDispatcher != null)
            {
                DynamoViewModel.UIDispatcher.Invoke(UpdateMessages);
            }
            else
            {
                UpdateMessages();
            }
            ErrorBubble.ChangeInfoBubbleStateCommand.Execute(InfoBubbleViewModel.State.Pinned);
        }

        private void UpdateErrorBubblePosition()
        {
            if (ErrorBubble == null)
                return;
            var data = new InfoBubbleDataPacket
            {
                TopLeft = GetTopLeft(),
                BotRight = GetBotRight()
            };
            ErrorBubble.UpdatePositionCommand.Execute(data);
        }

        private void ShowHelp(object parameter)
        {
            OnRequestShowNodeHelp(this, new NodeDialogEventArgs(NodeModel));
            Analytics.TrackEvent(Actions.ViewDocumentation, Categories.NodeContextMenuOperations, NodeModel.Name);
        }

        private bool CanShowHelp(object parameter)
        {
            return true;
        }

        private void ShowRename(object parameter)
        {
            OnRequestShowNodeRename(this, new NodeDialogEventArgs(NodeModel));
            Analytics.TrackEvent(Actions.Rename, Categories.NodeContextMenuOperations);
        }

        private bool CanShowRename(object parameter)
        {
            return true;
        }

        private bool CanDeleteNode(object parameter)
        {
            return true;
        }

        private void DeleteNodeAndItsConnectors(object parameter)
        {
            var command = new DynamoModel.DeleteModelCommand(nodeLogic.GUID);
            DynamoViewModel.ExecuteCommand(command);
            OnRemoved(this, EventArgs.Empty);
            Analytics.TrackEvent(Actions.Delete, Categories.NodeContextMenuOperations, nodeLogic.Name);
        }

        private void SetLacingType(object param)
        {
            DynamoViewModel.ExecuteCommand(
                new DynamoModel.UpdateModelValueCommand(
                    Guid.Empty, NodeModel.GUID, nameof(ArgumentLacing), param.ToString()));

            DynamoViewModel.RaiseCanExecuteUndoRedo();

            Analytics.TrackEvent(Actions.Set, Categories.NodeContextMenuOperations, "Lacing");
        }

        private bool CanSetLacingType(object param)
        {
            // Only allow setting of lacing strategy when it is not disabled.
            return (ArgumentLacing != LacingStrategy.Disabled);
        }

        private void ViewCustomNodeWorkspace(object parameter)
        {
            var f = (nodeLogic as Function);
            if (f != null)
                DynamoViewModel.FocusCustomNodeWorkspace(f.Definition.FunctionId);
        }

        private bool CanViewCustomNodeWorkspace(object parameter)
        {
            return nodeLogic.IsCustomFunction;
        }

        private void inports_collectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            //The visual height of the node is bound to preferred height.
            //PreferredHeight = Math.Max(inPorts.Count * 20 + 10, outPorts.Count * 20 + 10); //spacing for inputs + title space + bottom space

            if (e.Action == NotifyCollectionChangedAction.Add)
            {
                //create a new port view model
                foreach (var item in e.NewItems)
                {
                    PortViewModel inportViewModel = SubscribeInPortEvents(item as PortModel);
                    InPorts.Add(inportViewModel);
                }
            }
            else if (e.Action == NotifyCollectionChangedAction.Remove)
            {
                //remove the port view model whose model item
                //is the one passed in
                foreach (var item in e.OldItems)
                {
                    PortViewModel portToRemove = UnSubscribePortEvents(InPorts.ToList().First(x => x.PortModel == item)); ;
                    InPorts.Remove(portToRemove);
                    portToRemove.Dispose();
                }
            }
            else if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                foreach (var p in InPorts)
                {
                    UnSubscribePortEvents(p);
                    p.Dispose();
                }
                InPorts.Clear();
            }
        }

        private void outports_collectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            //The visual height of the node is bound to preferred height.
            //PreferredHeight = Math.Max(inPorts.Count * 20 + 10, outPorts.Count * 20 + 10); //spacing for inputs + title space + bottom space

            if (e.Action == NotifyCollectionChangedAction.Add)
            {
                //create a new port view model
                foreach (var item in e.NewItems)
                {
                    PortViewModel outportViewModel = SubscribeOutPortEvents(item as PortModel);
                    OutPorts.Add(outportViewModel);
                }
            }
            else if (e.Action == NotifyCollectionChangedAction.Remove)
            {
                //remove the port view model whose model item is the
                //one passed in
                foreach (var item in e.OldItems)
                {
                    PortViewModel portToRemove = UnSubscribePortEvents(OutPorts.ToList().First(x => x.PortModel == item));
                    OutPorts.Remove(portToRemove);
                    portToRemove.Dispose();
                }
            }
            else if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                foreach (var p in OutPorts)
                {
                    UnSubscribePortEvents(p);
                    p.Dispose();
                }
                OutPorts.Clear();
            }
        }


        /// <summary>
        /// Registers the in port events.
        /// </summary>
        /// <param name="item">PortModel.</param>
        /// <returns></returns>
        protected virtual PortViewModel SubscribeInPortEvents(PortModel item)
        {
            InPortViewModel portViewModel = new InPortViewModel(this, item);
            portViewModel.MouseEnter += OnRectangleMouseEnter;
            portViewModel.MouseLeave += OnRectangleMouseLeave;
            portViewModel.MouseLeftButtonDown += OnMouseLeftButtonDown;
            return portViewModel;
        }

        /// <summary>
        /// Registers the out port events.
        /// </summary>
        /// <param name="item">PortModel.</param>
        /// <returns></returns>
        protected virtual PortViewModel SubscribeOutPortEvents(PortModel item)
        {
            OutPortViewModel portViewModel = new OutPortViewModel(this, item);
            portViewModel.MouseEnter += OnRectangleMouseEnter;
            portViewModel.MouseLeave += OnRectangleMouseLeave;
            portViewModel.MouseLeftButtonDown += OnMouseLeftButtonDown;
            return portViewModel;
        }


        /// <summary>
        /// Unsubscribe port events.
        /// </summary>
        /// <param name="item">The PortViewModel.</param>
        /// <returns></returns>
        private PortViewModel UnSubscribePortEvents(PortViewModel item)
        {
            item.MouseEnter -= OnRectangleMouseEnter;
            item.MouseLeave -= OnRectangleMouseLeave;
            item.MouseLeftButtonDown -= OnMouseLeftButtonDown;
            return item;
        }


        /// <summary>
        /// Handles the MouseLeftButtonDown event of the port control.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
        private void OnMouseLeftButtonDown(object sender, EventArgs e)
        {
            PortViewModel portViewModel = sender as PortViewModel;
            portViewModel.EventType = PortEventType.MouseLeftButtonDown;
            if (SnapInputEvent != null)
                SnapInputEvent(portViewModel);
        }

        /// <summary>
        /// Handles the MouseLeave event of the port control.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
        private void OnRectangleMouseLeave(object sender, EventArgs e)
        {
            PortViewModel portViewModel = sender as PortViewModel;
            portViewModel.EventType = PortEventType.MouseLeave;
            if (SnapInputEvent != null)
                SnapInputEvent(portViewModel);
        }

        /// <summary>
        /// Handles the MouseEnter event of the port control.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
        private void OnRectangleMouseEnter(object sender, EventArgs e)
        {
            PortViewModel portViewModel = sender as PortViewModel;
            portViewModel.EventType = PortEventType.MouseEnter;
            if (SnapInputEvent != null)
                SnapInputEvent(portViewModel);
        }


        private void ToggleIsVisible(object parameter)
        {
            // Invert the visibility before setting the value
            var visibility = (!nodeLogic.IsVisible).ToString();
            var command = new DynamoModel.UpdateModelValueCommand(Guid.Empty,
                new[] { nodeLogic.GUID }, "IsVisible", visibility);

            DynamoViewModel.Model.ExecuteCommand(command);
            DynamoViewModel.RaiseCanExecuteUndoRedo();

            Analytics.TrackEvent(Actions.Preview, Categories.NodeContextMenuOperations, visibility);
        }

        private bool CanVisibilityBeToggled(object parameter)
        {
            return true;
        }

        private void SetState(object parameter)
        {
            nodeLogic.State = (ElementState)parameter;
        }

        private bool CanSetState(object parameter)
        {
            if (parameter is ElementState)
                return true;
            return false;
        }

        private void Select(object parameter)
        {
            //this logic has been moved to the view
            //because it depends on Keyboard modifiers.

            //if (!nodeLogic.IsSelected)
            //{
            //    if (!Keyboard.IsKeyDown(Key.LeftShift) && !Keyboard.IsKeyDown(Key.RightShift))
            //    {
            //        DynamoSelection.Instance.ClearSelection();
            //    }

            //    if (!DynamoSelection.Instance.Selection.Contains(nodeLogic))
            //        DynamoSelection.Instance.Selection.Add(nodeLogic);
            //}
            //else
            //{
            //    if (Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift))
            //    {
            //        DynamoSelection.Instance.Selection.Remove(nodeLogic);
            //    }
            //}

            //if the node is not already selected
            //then clear the selection

            OnRequestsSelection(this, EventArgs.Empty);
        }

        private bool CanSelect(object parameter)
        {
            return true;
        }

        private void SetModelSize(object parameter)
        {
            var size = parameter as double[];
            NodeModel.SetSize(size[0], size[1]);
        }

        private bool CanSetModelSize(object parameter)
        {
            var size = parameter as double[];
            if (size == null)
            {
                return false;
            }

            return NodeModel.Width != size[0] || NodeModel.Height != size[1];
        }

        private void GotoWorkspace(object parameters)
        {
            DynamoViewModel.GoToWorkspace((NodeLogic as Function).Definition.FunctionId);
        }

        private bool CanGotoWorkspace(object parameters)
        {
            if (NodeLogic is Function)
            {
                return true;
            }

            return false;
        }

        private void CreateGroup(object parameters)
        {
            DynamoViewModel.AddAnnotationCommand.Execute(null);
            Analytics.TrackEvent(Actions.Create, Categories.NodeContextMenuOperations, "Group");
        }

        private bool CanCreateGroup(object parameters)
        {
            var groups = WorkspaceViewModel.Model.Annotations;
            //Create Group should be disabled when a group is selected
            if (groups.Any(x => x.IsSelected))
            {
                return false;
            }

            //Create Group should be disabled when a node selected is already in a group
            if (!groups.Any(x => x.IsSelected))
            {
                var modelSelected = DynamoSelection.Instance.Selection.OfType<ModelBase>().Where(x => x.IsSelected);
                foreach (var model in modelSelected)
                {
                    if (groups.ContainsModel(model.GUID))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private void ToggleIsFrozen(object parameters)
        {
            var node = this.nodeLogic;
            if (node != null)
            {
                var oldFrozen = (!node.isFrozenExplicitly).ToString();
                var command = new DynamoModel.UpdateModelValueCommand(Guid.Empty,
                    new[] { node.GUID }, "IsFrozen", oldFrozen);

                DynamoViewModel.Model.ExecuteCommand(command);
            }
            else if (DynamoSelection.Instance.Selection.Any())
            {
                node = DynamoSelection.Instance.Selection.Cast<NodeModel>().First();
                node.IsFrozen = !node.IsFrozen;
            }

            RaiseFrozenPropertyChanged();

            Analytics.TrackEvent(Actions.Freeze, Categories.NodeContextMenuOperations);
        }

        private void RaiseFrozenPropertyChanged()
        {
            RaisePropertyChanged("IsFrozen");
            RaisePropertyChangedOnDownStreamNodes();
        }

        /// <summary>
        /// When a node is frozen, raise the IsFrozen property changed event on
        /// all its downstream nodes, to ensure UI updates correctly.
        /// </summary>
        private void RaisePropertyChangedOnDownStreamNodes()
        {
            HashSet<NodeModel> nodes = new HashSet<NodeModel>();
            this.nodeLogic.GetDownstreamNodes(this.nodeLogic, nodes);

            foreach (var inode in nodes)
            {
                var current = this.WorkspaceViewModel.Nodes.FirstOrDefault(x => x.NodeLogic == inode);
                if (current != null)
                {
                    current.RaisePropertyChanged("IsFrozen");
                    current.HandleColorOverlayChange();
                }
            }
        }

        private void UngroupNode(object parameters)
        {
            WorkspaceViewModel.DynamoViewModel.UngroupModelCommand.Execute(null);
            Analytics.TrackEvent(Actions.RemovedFrom, Categories.NodeContextMenuOperations, "Node");
        }

        private bool CanUngroupNode(object parameters)
        {
            var groups = WorkspaceViewModel.Model.Annotations;
            if (!groups.Any(x => x.IsSelected))
            {
                return (groups.ContainsModel(NodeLogic.GUID));
            }
            return false;
        }

        private void AddToGroup(object parameters)
        {
            WorkspaceViewModel.DynamoViewModel.AddModelsToGroupModelCommand.Execute(null);
            Analytics.TrackEvent(Actions.AddedTo, Categories.NodeContextMenuOperations, "Node");
        }

        private bool CanAddToGroup(object parameters)
        {
            var selectedGroups = WorkspaceViewModel.Model.Annotations
                .Where(x => x.IsSelected);

            if (selectedGroups.Any() && 
                !selectedGroups.All(x => !x.IsExpanded)) 
            {
                return !(WorkspaceViewModel.Model.Annotations.ContainsModel(NodeLogic.GUID));
            }
            return false;
        }

        

        private void SelectUpstreamNeighbours(object parameters)
        {
            NodeModel.SelectUpstreamNeighbours();

            var upstreamNodes = NodeModel
                .AllUpstreamNodes(new List<NodeModel>())
                .ToList();

            upstreamNodes.Add(NodeModel);

            SelectRelatedGroupsToNodes(upstreamNodes);
        }
        
        private void SelectDownstreamNeighbours(object parameters)
        {
            NodeModel.SelectDownstreamNeighbours();

            var downstreamNodes = NodeModel
                .AllDownstreamNodes(new List<NodeModel>())
                .ToList();

            downstreamNodes.Add(NodeModel);

            SelectRelatedGroupsToNodes(downstreamNodes);
        }

        private void SelectDownstreamAndUpstreamNeighbours(object parameters)
        {
            NodeModel.SelectUpstreamAndDownstreamNeighbours();
            
            var nodesSelected = NodeModel
                .AllUpstreamNodes(new List<NodeModel>())
                .ToList();

            nodesSelected.AddRange(NodeModel
                .AllDownstreamNodes(new List<NodeModel>())
                .ToList());

            nodesSelected.Add(NodeModel);

            SelectRelatedGroupsToNodes(nodesSelected);

        }


        private void SelectRelatedGroupsToNodes(List<NodeModel> nodes)
        {
            var nodesGUIDS = nodes.Select(n => n.GUID);
            var groups = WorkspaceViewModel.Annotations;
            foreach (var group in groups)
            {
                var groupsNodesGUIDS = group.Nodes.Select(n => n.GUID);

                if (groupsNodesGUIDS.Intersect(nodesGUIDS).Any())
                    group.AddGroupAndGroupedNodesToSelection();
            }
        }
        
        #region Private Helper Methods
        internal Point GetTopLeft()
        {
            return new Point(NodeModel.X, NodeModel.Y);
        }

        internal Point GetBotRight()
        {
            return new Point(NodeModel.X + NodeModel.Width, NodeModel.Y + NodeModel.Height);
        }
        #endregion

    }

    public class NodeDialogEventArgs : EventArgs
    {
        public NodeModel Model { get; set; }
        public bool Handled { get; set; }
        public NodeDialogEventArgs(NodeModel model)
        {
            Model = model;
            Handled = false;
        }
    }
}
