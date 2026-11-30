using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using CoreNodeModels.Input;
using Dynamo.Controls;
using Dynamo.Graph.Nodes;
using Dynamo.Graph.Workspaces;
using Dynamo.ViewModels;
using DynamoCoreWpfTests.Utility;
using NUnit.Framework;

namespace DynamoCoreWpfTests
{
    /// <summary>
    /// Tests for the AI-touched halo (DYN-10999): the soft purple glow drawn behind nodes the
    /// AI Assistant placed, modified or moved, and the AI Assistant badge (DYN-11000) drawn on
    /// nodes it placed or modified.
    /// </summary>
    public class AITouchedHaloTests : DynamoTestUIBase
    {
        private const string TurnA = "turn-a";

        private WorkspaceModel Workspace => ViewModel.Model.CurrentWorkspace;

        private NodeModel AddNumberNode()
        {
            var node = new DoubleInput();
            Workspace.AddAndRegisterNode(node, false);
            DispatcherUtil.DoEvents();
            return node;
        }

        private NodeViewModel ViewModelOf(NodeModel node)
        {
            return ViewModel.CurrentSpaceViewModel.Nodes.Single(n => n.NodeModel == node);
        }

        private NodeView ViewOf(NodeModel node)
        {
            DispatcherUtil.DoEvents();
            return NodeViewWithGuid(node.GUID.ToString());
        }

        [Test]
        [Category("UnitTests")]
        public void UntouchedNodeHasNoHalo()
        {
            var node = AddNumberNode();

            Assert.AreEqual(0, ViewModelOf(node).AIHaloOpacity);
            Assert.IsNull(ViewOf(node).AIHalo, "The halo is only created for nodes that need one.");
        }

        [Test]
        [Category("UnitTests")]
        public void PlacedNodeShowsFullHalo()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            var halo = ViewOf(node).AIHalo;
            Assert.IsNotNull(halo);
            Assert.AreEqual(Visibility.Visible, halo.Visibility);
            Assert.AreEqual(NodeViewModel.AIHaloFullOpacity, halo.Opacity);
        }

        [Test]
        [Category("UnitTests")]
        public void ModifiedNodeShowsFullHalo()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            var halo = ViewOf(node).AIHalo;
            Assert.IsNotNull(halo);
            Assert.AreEqual(Visibility.Visible, halo.Visibility);
            Assert.AreEqual(NodeViewModel.AIHaloFullOpacity, halo.Opacity);
        }

        [Test]
        [Category("UnitTests")]
        public void MovedOnlyNodeShowsHaloAtFortyPercent()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Moved, TurnA, null, "0, 0", "100, 50");

            Assert.AreEqual(0.4, NodeViewModel.AIHaloMovedOpacity);
            var halo = ViewOf(node).AIHalo;
            Assert.IsNotNull(halo);
            Assert.AreEqual(Visibility.Visible, halo.Visibility);
            Assert.AreEqual(NodeViewModel.AIHaloMovedOpacity, halo.Opacity);
        }

        [Test]
        [Category("UnitTests")]
        public void MovedNodeThatIsThenModifiedShowsFullHalo()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Moved, TurnA, null, "0, 0", "100, 50");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            Assert.AreEqual(NodeViewModel.AIHaloFullOpacity, ViewOf(node).AIHalo.Opacity);
        }

        [Test]
        [Category("UnitTests")]
        public void HaloHidesWhenTheChangeRecordIsCleared()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            Assert.AreEqual(Visibility.Visible, ViewOf(node).AIHalo.Visibility);

            Workspace.ClearAIChanges();

            Assert.AreEqual(0, ViewModelOf(node).AIHaloOpacity);
            Assert.AreEqual(Visibility.Collapsed, ViewOf(node).AIHalo.Visibility);
        }

        [Test]
        [Category("UnitTests")]
        public void HaloOpacityChangeIsAnnounced()
        {
            var node = AddNumberNode();
            var raised = new List<string>();
            System.ComponentModel.PropertyChangedEventHandler handler = (s, e) => raised.Add(e.PropertyName);
            var nodeViewModel = ViewModelOf(node);
            nodeViewModel.PropertyChanged += handler;
            try
            {
                Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            }
            finally
            {
                nodeViewModel.PropertyChanged -= handler;
            }

            CollectionAssert.Contains(raised, nameof(NodeViewModel.AIHaloOpacity));
        }

        [Test]
        [Category("UnitTests")]
        public void HaloSitsBehindTheNodeAndLeavesItUnchanged()
        {
            var node = AddNumberNode();
            var nodeView = ViewOf(node);
            var partsBefore = nodeView.grid.Children.OfType<UIElement>().ToList();
            var bodyFill = NodePart<Rectangle>(nodeView, "nodeBackground").Fill;
            var headerFill = NodePart<Border>(nodeView, "nameBackground").Background;

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            var halo = ViewOf(node).AIHalo;
            var badge = ViewOf(node).AIBadge;

            // Behind every other part of the node.
            var haloZIndex = Panel.GetZIndex(halo);
            foreach (var child in nodeView.grid.Children.OfType<UIElement>().Where(c => c != halo))
            {
                Assert.Less(haloZIndex, Panel.GetZIndex(child));
            }

            // Extends past the node edge and never takes mouse clicks.
            Assert.AreEqual(new Thickness(-8), halo.Margin);
            Assert.IsFalse(halo.IsHitTestVisible);
            Assert.IsFalse(badge.IsHitTestVisible);

            // The halo and the badge are the only new parts, and the node's fill is unchanged.
            // Part opacities are not compared: some parts fade in over 0.2 s, so their value
            // depends on test timing.
            var partsAfter = nodeView.grid.Children.OfType<UIElement>()
                .Where(c => c != halo && c != badge).ToList();
            CollectionAssert.AreEqual(partsBefore, partsAfter);
            Assert.AreSame(bodyFill, NodePart<Rectangle>(nodeView, "nodeBackground").Fill);
            Assert.AreSame(headerFill, NodePart<Border>(nodeView, "nameBackground").Background);
            Assert.AreEqual(1.0, nodeView.grid.Opacity);
        }

        private static T NodePart<T>(NodeView nodeView, string name) where T : FrameworkElement
        {
            return nodeView.grid.Children.OfType<T>().Single(e => e.Name == name);
        }

        [Test]
        [Category("UnitTests")]
        public void NodeBorderIsHiddenWhileHaloShowsAndRestoredAfter()
        {
            var node = AddNumberNode();
            var nodeView = ViewOf(node);
            var borderBrushBefore = nodeView.nodeBorder.BorderBrush;
            var borderThicknessBefore = nodeView.nodeBorder.BorderThickness;

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            DispatcherUtil.DoEvents();

            Assert.AreEqual(Brushes.Transparent, nodeView.nodeBorder.BorderBrush,
                "No pale ring between the node and the halo.");
            Assert.AreEqual(borderThicknessBefore, nodeView.nodeBorder.BorderThickness,
                "The node keeps its size.");

            Workspace.ClearAIChanges();
            DispatcherUtil.DoEvents();

            Assert.AreSame(borderBrushBefore, nodeView.nodeBorder.BorderBrush);
        }

        [Test]
        [Category("UnitTests")]
        public void HaloUsesTheAIPurpleColor()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            var glow = ((Grid)ViewOf(node).AIHalo).Children.OfType<Border>().Single();

            Assert.AreEqual((Color)ColorConverter.ConvertFromString("#A76EF5"), ((SolidColorBrush)glow.Background).Color);
            Assert.IsNotNull(glow.Effect, "The glow is blurred.");
            Assert.IsInstanceOf<BitmapCache>(ViewOf(node).AIHalo.CacheMode, "The blurred glow is cached as a bitmap.");
        }

        [Test]
        [Category("UnitTests")]
        public void UntouchedNodeHasNoBadge()
        {
            var node = AddNumberNode();

            Assert.IsFalse(ViewModelOf(node).ShowAIBadge);
            Assert.IsNull(ViewOf(node).AIBadge, "The badge is only created for nodes that need one.");
        }

        [Test]
        [Category("UnitTests")]
        public void PlacedNodeShowsBadge()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            Assert.IsTrue(ViewModelOf(node).ShowAIBadge);
            var badge = ViewOf(node).AIBadge;
            Assert.IsNotNull(badge);
            Assert.AreEqual(Visibility.Visible, badge.Visibility);
        }

        [Test]
        [Category("UnitTests")]
        public void ModifiedNodeShowsBadge()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            Assert.IsTrue(ViewModelOf(node).ShowAIBadge);
            var badge = ViewOf(node).AIBadge;
            Assert.IsNotNull(badge);
            Assert.AreEqual(Visibility.Visible, badge.Visibility);
        }

        [Test]
        [Category("UnitTests")]
        public void MovedOnlyNodeHasNoBadge()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Moved, TurnA, null, "0, 0", "100, 50");

            Assert.IsFalse(ViewModelOf(node).ShowAIBadge);
            Assert.IsNull(ViewOf(node).AIBadge, "Moved nodes are the quietest: halo only, no badge.");
            Assert.IsNotNull(ViewOf(node).AIHalo, "The 40% halo is still shown.");
        }

        [Test]
        [Category("UnitTests")]
        public void MovedNodeThatIsThenModifiedShowsBadge()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Moved, TurnA, null, "0, 0", "100, 50");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            Assert.AreEqual(Visibility.Visible, ViewOf(node).AIBadge.Visibility);
        }

        [Test]
        [Category("UnitTests")]
        public void BadgeHidesWhenTheChangeRecordIsCleared()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            Assert.AreEqual(Visibility.Visible, ViewOf(node).AIBadge.Visibility);

            Workspace.ClearAIChanges();

            Assert.IsFalse(ViewModelOf(node).ShowAIBadge);
            Assert.AreEqual(Visibility.Collapsed, ViewOf(node).AIBadge.Visibility);
        }

        [Test]
        [Category("UnitTests")]
        public void BadgeChangeIsAnnounced()
        {
            var node = AddNumberNode();
            var raised = new List<string>();
            System.ComponentModel.PropertyChangedEventHandler handler = (s, e) => raised.Add(e.PropertyName);
            var nodeViewModel = ViewModelOf(node);
            nodeViewModel.PropertyChanged += handler;
            try
            {
                Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            }
            finally
            {
                nodeViewModel.PropertyChanged -= handler;
            }

            CollectionAssert.Contains(raised, nameof(NodeViewModel.ShowAIBadge));
        }

        [Test]
        [Category("UnitTests")]
        public void BadgeIsCentredOnTheTopRightCornerAndInFrontOfTheNode()
        {
            var node = AddNumberNode();
            var nodeView = ViewOf(node);

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            var badge = (Grid)ViewOf(node).AIBadge;

            // 24px disc plus a 1.5px white ring on each side.
            Assert.AreEqual(27, NodeView.AIBadgeSize);
            Assert.AreEqual(NodeView.AIBadgeSize, badge.Width);
            Assert.AreEqual(NodeView.AIBadgeSize, badge.Height);
            Assert.IsNotNull(badge.Children.OfType<Image>().Single().Source);

            // Top-right corner of the node, pulled out by half its size so its centre sits on the corner.
            Assert.AreEqual(HorizontalAlignment.Right, badge.HorizontalAlignment);
            Assert.AreEqual(VerticalAlignment.Top, badge.VerticalAlignment);
            Assert.AreEqual(Grid.GetRow(nodeView.nodeBorder), Grid.GetRow(badge), "Same top edge as the node.");
            Assert.AreEqual(new Thickness(0, -13.5, -13.5, 0), badge.Margin);

            // In front of every other part of the node, including the zoomed-out overlay, and
            // never takes mouse clicks.
            var badgeZIndex = Panel.GetZIndex(badge);
            foreach (var child in nodeView.grid.Children.OfType<UIElement>().Where(c => c != badge))
            {
                Assert.Greater(badgeZIndex, Panel.GetZIndex(child));
            }
            Assert.IsFalse(badge.IsHitTestVisible);
        }

        [Test]
        [Category("UnitTests")]
        public void BadgeIsNotShownWhenZoomedOut()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            var badgeImage = ((Grid)ViewOf(node).AIBadge).Children.OfType<Image>().Single();
            var workspaceViewModel = ViewModel.CurrentSpaceViewModel;

            // Zoomed out, below the 0.4 threshold where nodes switch to their zoomed-out look
            workspaceViewModel.Zoom = 0.3;
            DispatcherUtil.DoEvents();
            Assert.AreEqual(Visibility.Collapsed, badgeImage.Visibility);

            // Zoomed back in
            workspaceViewModel.Zoom = 0.6;
            DispatcherUtil.DoEvents();
            Assert.AreEqual(Visibility.Visible, badgeImage.Visibility);
        }

        [Test]
        [Category("UnitTests")]
        public void BadgeAddedWhileZoomedOutIsNotShown()
        {
            ViewModel.CurrentSpaceViewModel.Zoom = 0.3;
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            DispatcherUtil.DoEvents();

            var badgeImage = ((Grid)ViewOf(node).AIBadge).Children.OfType<Image>().Single();
            Assert.AreEqual(Visibility.Collapsed, badgeImage.Visibility);
        }

        #region DYN-11014 acceptance: reported GUIDs, persistence and dirty state

        private static bool IsHighlighted(NodeView view)
        {
            return view.AIHalo != null && view.AIHalo.Visibility == Visibility.Visible;
        }

        private HashSet<System.Guid> HighlightedNodeGuids()
        {
            DispatcherUtil.DoEvents();
            return ViewModel.CurrentSpaceViewModel.Nodes
                .Where(n => IsHighlighted(NodeViewWithGuid(n.NodeModel.GUID.ToString())))
                .Select(n => n.NodeModel.GUID)
                .ToHashSet();
        }

        [Test]
        [Category("UnitTests")]
        public void WhenToolCallsReportNodesThenHighlightedNodeGuidsEqualTheReportedGuids()
        {
            var placed = AddNumberNode();
            var modified = AddNumberNode();
            var moved = AddNumberNode();
            var untouched = AddNumberNode();

            // The GUIDs the tool calls reported, one change of each kind.
            var reported = new HashSet<System.Guid> { placed.GUID, modified.GUID, moved.GUID };
            Workspace.RecordAINodeChange(placed.GUID, AIChangeKind.Placed, TurnA);
            Workspace.RecordAINodeChange(modified.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Workspace.RecordAINodeChange(moved.GUID, AIChangeKind.Moved, TurnA, null, "0, 0", "100, 50");

            var highlighted = HighlightedNodeGuids();

            Assert.IsTrue(reported.SetEquals(highlighted));
            CollectionAssert.DoesNotContain(highlighted, untouched.GUID);
            CollectionAssert.AreEquivalent(reported, Workspace.GetAITurnSummary(TurnA).NodeIds);
        }

        [Test]
        [Category("UnitTests")]
        public void WhenTheTurnReportsNothingThenNoNodeIsHighlighted()
        {
            AddNumberNode();
            AddNumberNode();

            Assert.IsEmpty(HighlightedNodeGuids());
        }

        [Test]
        [Category("UnitTests")]
        public void WhenTheWorkspaceIsSavedAndReopenedThenNoNodeIsHighlighted()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            Assert.IsNotEmpty(HighlightedNodeGuids());

            var path = System.IO.Path.Combine(TempFolder, System.Guid.NewGuid().ToString("N") + ".dyn");
            ViewModel.SaveAs(path);
            ViewModel.CloseHomeWorkspaceCommand.Execute(null);
            ViewModel.OpenCommand.Execute(path);
            DispatcherUtil.DoEvents();

            Assert.AreEqual(1, Workspace.Nodes.Count());
            Assert.IsNull(Workspace.Nodes.Single().AIChange);
            Assert.IsEmpty(HighlightedNodeGuids());
            Assert.IsEmpty(Workspace.GetAITurnSummaries());
        }

        [Test]
        [Category("UnitTests")]
        public void WhenTheHighlightsAreDismissedThenTheWorkspaceIsNotDirty()
        {
            var node = AddNumberNode();
            Workspace.HasUnsavedChanges = false;

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            Assert.IsFalse(Workspace.HasUnsavedChanges, "Recording a change does not dirty the workspace.");
            Assert.IsNotEmpty(HighlightedNodeGuids());

            Workspace.ClearAIChanges();
            DispatcherUtil.DoEvents();

            Assert.IsEmpty(HighlightedNodeGuids());
            Assert.IsFalse(Workspace.HasUnsavedChanges, "Dismissing the highlights does not dirty the workspace.");
        }

        #endregion
    }
}
