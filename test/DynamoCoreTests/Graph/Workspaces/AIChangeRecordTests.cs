using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using CoreNodeModels.Input;
using Dynamo.Graph;
using Dynamo.Graph.Connectors;
using Dynamo.Graph.Nodes;
using Dynamo.Graph.Workspaces;
using Dynamo.Models;
using Newtonsoft.Json;
using NUnit.Framework;
using DefineDataNode = CoreNodeModels.DefineData;
using WatchNode = CoreNodeModels.Watch;

namespace Dynamo.Tests
{
    /// <summary>
    /// Tests for the AI change record (DYN-10998): what an AI Assistant turn did to each node, each
    /// turn's own history and deletion totals, and when a node's current record is cleared.
    /// </summary>
    [TestFixture]
    class AIChangeRecordTests : DynamoModelTestBase
    {
        private const string TurnA = "turn-a";
        private const string TurnB = "turn-b";

        private WorkspaceModel Workspace => CurrentDynamoModel.CurrentWorkspace;

        private NodeModel AddNumberNode()
        {
            return AddNode(new DoubleInput());
        }

        private T AddNode<T>(T node) where T : NodeModel
        {
            if (Workspace is HomeWorkspaceModel home)
            {
                home.RunSettings.RunType = RunType.Manual;
            }

            Workspace.AddAndRegisterNode(node, false);
            return node;
        }

        private (NodeModel before, WatchNode watch, NodeModel after) AddChainThroughInlineWatch()
        {
            var before = AddNumberNode();
            var watch = AddNode(new WatchNode());
            var after = AddNode(new WatchNode());
            Assert.IsNotNull(ConnectorModel.Make(before, watch, 0, 0));
            Assert.IsNotNull(ConnectorModel.Make(watch, after, 0, 0));
            return (before, watch, after);
        }

        /// <summary>Runs an edit as DynamoMCP does: inside a BeginAIEdit scope.</summary>
        private void AsAIEdit(Action edit)
        {
            using (Workspace.BeginAIEdit())
            {
                edit();
            }
        }

        #region What a turn records

        [Test]
        [Category("UnitTests")]
        public void TurnListsExactlyTheNodesItTouchedWithTheirKinds()
        {
            var placed = AddNumberNode();
            var modified = AddNumberNode();
            var moved = AddNumberNode();
            var untouched = AddNumberNode();

            Workspace.RecordAINodeChange(placed.GUID, AIChangeKind.Placed, TurnA);
            Workspace.RecordAINodeChange(modified.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Workspace.RecordAINodeChange(moved.GUID, AIChangeKind.Moved, TurnA, null, "0, 0", "100, 50");

            var summary = Workspace.GetAITurnSummary(TurnA);
            Assert.IsNotNull(summary);
            CollectionAssert.AreEqual(new[] { placed.GUID, modified.GUID, moved.GUID }, summary.NodeIds);
            CollectionAssert.AreEqual(
                new[] { AIChangeKind.Placed, AIChangeKind.Modified, AIChangeKind.Moved },
                summary.Nodes.Select(n => n.Kind));

            Assert.AreEqual(AIChangeKind.Placed, placed.AIChange.Kind);
            Assert.AreEqual(AIChangeKind.Modified, modified.AIChange.Kind);
            Assert.AreEqual(AIChangeKind.Moved, moved.AIChange.Kind);
            Assert.IsTrue(placed.IsRecentlyModifiedByAI);
            Assert.IsNull(untouched.AIChange);
            Assert.IsFalse(untouched.IsRecentlyModifiedByAI);
        }

        [Test]
        [Category("UnitTests")]
        public void ModifiedNodeCarriesInputNameAndBeforeAndAfter()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "2", "3");

            var change = node.AIChange.InputChanges.Single();
            Assert.AreEqual("Value", change.InputName);
            Assert.AreEqual("1", change.Before, "Keeps the value from before the turn.");
            Assert.AreEqual("3", change.After, "Follows the latest value.");
            Assert.AreEqual(node.GUID, node.AIChange.NodeId);
            Assert.AreEqual(TurnA, node.AIChange.TurnId);
            Assert.AreEqual(1, node.AIChange.TurnNumber);
        }

        [Test]
        [Category("UnitTests")]
        public void SeveralInputsKeepTheOrderTheyWereFirstChanged()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "x", null, "A.out");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "x", "A.out", "B.out");

            var inputs = node.AIChange.InputChanges;
            CollectionAssert.AreEqual(new[] { "x", "Value" }, inputs.Select(i => i.InputName));
            Assert.IsNull(inputs[0].Before);
            Assert.AreEqual("B.out", inputs[0].After);
        }

        [Test]
        [Category("UnitTests")]
        public void LongValuesAreStoredInFull()
        {
            var node = AddNumberNode();
            var before = new string('a', 5000);
            var after = new string('a', 4999) + "b";

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Script", before, after);

            var change = node.AIChange.InputChanges.Single();
            Assert.AreEqual(before, change.Before);
            Assert.AreEqual(after, change.After);
        }

        [Test]
        [Category("UnitTests")]
        public void ModifiedWithoutAnInputNameIsRejected()
        {
            var node = AddNumberNode();

            Assert.Throws<ArgumentException>(() => Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA));
            Assert.Throws<ArgumentException>(() => Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, string.Empty, "1", "2"));
            Assert.IsNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void ChangeWithoutATurnIsRejected()
        {
            var node = AddNumberNode();

            Assert.Throws<ArgumentException>(() => Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, null));
            Assert.Throws<ArgumentException>(() => Workspace.RecordAINodeDeleted(node.GUID, string.Empty));
            Assert.Throws<ArgumentException>(() => Workspace.RecordAIConnectorRemoved(Guid.NewGuid(), 0, Guid.NewGuid(), 0, null));
        }

        [Test]
        [Category("UnitTests")]
        public void UnknownAndTransientNodesAreNeverRecorded()
        {
            var transient = AddNumberNode();
            transient.IsTransient = true;

            Workspace.RecordAINodeChange(Guid.NewGuid(), AIChangeKind.Placed, TurnA);
            Workspace.RecordAINodeChange(transient.GUID, AIChangeKind.Placed, TurnA);

            Assert.IsNull(transient.AIChange);
            CollectionAssert.IsEmpty(Workspace.GetAITurnSummaries(), "A node that cannot be recorded creates no empty turn.");
        }

        #endregion

        #region Net effect of a turn

        [Test]
        [Category("UnitTests")]
        public void ValueChangedBackInTheSameTurnLeavesNoRecord()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "2", "1");

            Assert.IsNull(node.AIChange);
            CollectionAssert.IsEmpty(Workspace.GetAITurnSummary(TurnA).NodeIds);
        }

        [Test]
        [Category("UnitTests")]
        public void NodeMovedBackToWhereItStartedLeavesNoRecord()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Moved, TurnA, null, "0, 0", "10, 10");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Moved, TurnA, null, "10, 10", "0, 0");

            Assert.IsNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void PlacedWinsOverLaterChangesInTheSameTurn()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "0", "5");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Moved, TurnA, null, "0, 0", "10, 10");

            Assert.AreEqual(AIChangeKind.Placed, node.AIChange.Kind);
            CollectionAssert.IsEmpty(node.AIChange.InputChanges);
        }

        [Test]
        [Category("UnitTests")]
        public void ModifiedWinsOverMovedAndAMoveSurvivesAValueChangedBack()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Moved, TurnA, null, "0, 0", "10, 10");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Assert.AreEqual(AIChangeKind.Modified, node.AIChange.Kind);

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "2", "1");
            Assert.AreEqual(AIChangeKind.Moved, node.AIChange.Kind);
        }

        #endregion

        #region Turns and their history

        [Test]
        [Category("UnitTests")]
        public void LaterTurnReplacesTheNodeRecordButTheEarlierTurnKeepsItsHistory()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "0", "5");

            Assert.AreEqual(AIChangeKind.Modified, node.AIChange.Kind);
            Assert.AreEqual(TurnB, node.AIChange.TurnId);
            Assert.AreEqual(2, node.AIChange.TurnNumber);

            var turnA = Workspace.GetAITurnSummary(TurnA);
            Assert.AreEqual(1, turnA.TurnNumber);
            CollectionAssert.AreEqual(new[] { node.GUID }, turnA.NodeIds);
            Assert.AreEqual(AIChangeKind.Placed, turnA.Nodes.Single().Kind);
            CollectionAssert.AreEqual(new[] { TurnA, TurnB }, Workspace.GetAITurnSummaries().Select(t => t.TurnId));
        }

        [Test]
        [Category("UnitTests")]
        public void LaterTurnThatNetsToNothingLeavesTheEarlierTurnsRecord()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "2", "3");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "3", "2");

            Assert.AreEqual(TurnA, node.AIChange?.TurnId);
            CollectionAssert.IsEmpty(Workspace.GetAITurnSummary(TurnB).NodeIds);
        }

        [Test]
        [Category("UnitTests")]
        public void RecordAPersonClearedIsNotBroughtBackByALaterTurn()
        {
            var node = AddNumberNode();

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            node.OnNodeModified();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "2", "3");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "3", "2");

            Assert.IsNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void RecordAPersonClearedIsNotBroughtBackWhenTheSameTurnComesBack()
        {
            var node = AddNumberNode();

            // Turn A marks the node, then turn B takes it over.
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "2", "3");

            // A person renames the node, which clears its record.
            node.Name = "Renamed";
            Assert.IsNull(node.AIChange);

            // Turn B comes back, marks the node again, then returns the value to where B started.
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "3", "4");
            Assert.AreEqual(TurnB, node.AIChange?.TurnId);
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "4", "2");

            Assert.IsNull(node.AIChange, "Turn A's mark, which the rename cleared, must not come back.");
            CollectionAssert.AreEqual(new[] { node.GUID }, Workspace.GetAITurnSummary(TurnA).NodeIds,
                "Turn A's own history is kept.");
        }

        [Test]
        [Category("UnitTests")]
        public void ClearAIChangesRemovesEverythingAndRestartsTurnNumbering()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            Workspace.ClearAIChanges();

            Assert.IsNull(node.AIChange);
            Assert.IsNull(Workspace.GetAITurnSummary(TurnA));
            CollectionAssert.IsEmpty(Workspace.GetAITurnSummaries());

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnB);
            Assert.AreEqual(1, node.AIChange.TurnNumber);
        }

        #endregion

        #region Deleted nodes and removed connections

        [Test]
        [Category("UnitTests")]
        public void DeletedNodesAreCountedOnceAndNotListed()
        {
            var existing = AddNumberNode();
            var modifiedThenDeleted = AddNumberNode();
            Workspace.RecordAINodeChange(modifiedThenDeleted.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            Workspace.RecordAINodeDeleted(existing.GUID, TurnA);
            Workspace.RecordAINodeDeleted(existing.GUID, TurnA);
            Workspace.RecordAINodeDeleted(Guid.NewGuid(), TurnA);
            Workspace.RecordAINodeDeleted(modifiedThenDeleted.GUID, TurnA);
            Workspace.RemoveAndDisposeNode(existing);
            Workspace.RemoveAndDisposeNode(modifiedThenDeleted);

            var summary = Workspace.GetAITurnSummary(TurnA);
            Assert.AreEqual(2, summary.DeletedNodeCount, "A node reported twice counts once; an unknown node is not counted.");
            CollectionAssert.IsEmpty(summary.NodeIds, "A deleted node is counted, not listed.");
        }

        [Test]
        [Category("UnitTests")]
        public void NodePlacedAndDeletedInTheSameTurnIsNeitherListedNorCounted()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            // A person's edit clears the node's record, but the turn still knows it placed the node.
            node.OnNodeModified();

            Workspace.RecordAINodeDeleted(node.GUID, TurnA);
            Workspace.RemoveAndDisposeNode(node);

            var summary = Workspace.GetAITurnSummary(TurnA);
            Assert.AreEqual(0, summary.DeletedNodeCount);
            CollectionAssert.IsEmpty(summary.NodeIds);
        }

        [Test]
        [Category("UnitTests")]
        public void NodePlacedInTheTurnAndReportedDeletedTwiceIsNotCounted()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            Workspace.RecordAINodeDeleted(node.GUID, TurnA);
            Workspace.RecordAINodeDeleted(node.GUID, TurnA);
            Workspace.RemoveAndDisposeNode(node);

            var summary = Workspace.GetAITurnSummary(TurnA);
            Assert.AreEqual(0, summary.DeletedNodeCount);
            CollectionAssert.IsEmpty(summary.NodeIds);
        }

        [Test]
        [Category("UnitTests")]
        public void RemovedConnectionsAreCountedAsTheTurnsNetEffect()
        {
            var a = Guid.NewGuid();
            var b = Guid.NewGuid();
            var c = Guid.NewGuid();

            // Existed before the turn and removed: counted, once.
            Workspace.RecordAIConnectorRemoved(a, 0, b, 0, TurnA);
            Workspace.RecordAIConnectorRemoved(a, 0, b, 0, TurnA);
            // Added and removed in the same turn: not counted.
            Workspace.RecordAIConnectorAdded(a, 0, c, 1, TurnA);
            Workspace.RecordAIConnectorRemoved(a, 0, c, 1, TurnA);
            // Removed and put back in the same turn: not counted.
            Workspace.RecordAIConnectorRemoved(b, 0, c, 0, TurnA);
            Workspace.RecordAIConnectorAdded(b, 0, c, 0, TurnA);

            Assert.AreEqual(1, Workspace.GetAITurnSummary(TurnA).RemovedConnectorCount);
        }

        [Test]
        [Category("UnitTests")]
        public void RepeatedConnectionReportsDoNotChangeTheCount()
        {
            var a = Guid.NewGuid();
            var b = Guid.NewGuid();
            var c = Guid.NewGuid();

            // Added in the turn, then reported removed twice: the net effect is still nothing.
            Workspace.RecordAIConnectorAdded(a, 0, b, 0, TurnA);
            Workspace.RecordAIConnectorRemoved(a, 0, b, 0, TurnA);
            Workspace.RecordAIConnectorRemoved(a, 0, b, 0, TurnA);
            Assert.AreEqual(0, Workspace.GetAITurnSummary(TurnA).RemovedConnectorCount);

            // Existed before the turn, removed, put back, then reported removed twice: counted once.
            Workspace.RecordAIConnectorRemoved(b, 0, c, 0, TurnA);
            Workspace.RecordAIConnectorAdded(b, 0, c, 0, TurnA);
            Workspace.RecordAIConnectorRemoved(b, 0, c, 0, TurnA);
            Workspace.RecordAIConnectorRemoved(b, 0, c, 0, TurnA);
            Assert.AreEqual(1, Workspace.GetAITurnSummary(TurnA).RemovedConnectorCount);
        }

        #endregion

        #region When a node's record is cleared

        [Test]
        [Category("UnitTests")]
        public void PersonEditingTheNodeClearsOnlyItsRecordAndNotTheTurnsHistory()
        {
            var edited = AddNumberNode();
            var other = AddNumberNode();
            Workspace.RecordAINodeChange(edited.GUID, AIChangeKind.Placed, TurnA);
            Workspace.RecordAINodeChange(other.GUID, AIChangeKind.Placed, TurnA);

            edited.OnNodeModified();

            Assert.IsNull(edited.AIChange);
            Assert.IsNotNull(other.AIChange, "Only the edited node loses its record.");
            CollectionAssert.AreEqual(new[] { edited.GUID, other.GUID }, Workspace.GetAITurnSummary(TurnA).NodeIds);
        }

        [Test]
        [Category("UnitTests")]
        public void MovingOrResizingTheNodeInCodeKeepsTheRecord()
        {
            // Align, layout and groups expanding move nodes in code; only a drag in the UI clears the record
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            node.CenterX += 50;
            node.CenterY += 50;
            node.SetSize(node.Width + 40, node.Height + 10);

            Assert.IsNotNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void UnpluggingAnInputClearsOnlyTheRecordOfTheNodeItFed()
        {
            var source = AddNumberNode();
            var target = AddNode(new WatchNode());
            var connector = ConnectorModel.Make(source, target, 0, 0);
            Assert.IsNotNull(connector);
            Workspace.RecordAINodeChange(source.GUID, AIChangeKind.Placed, TurnA);
            Workspace.RecordAINodeChange(target.GUID, AIChangeKind.Placed, TurnA);

            connector.Delete();

            Assert.IsNull(target.AIChange, "Its input was unplugged.");
            Assert.IsNotNull(source.AIChange, "The node at the other end of the wire keeps its record.");
        }

        [Test]
        [Category("UnitTests")]
        public void ChangingAValueClearsTheRecord()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            ((DoubleInput)node).Value = "5";

            Assert.IsNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void EditsDuringAnAIEditKeepTheRecord()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            AsAIEdit(() =>
            {
                node.OnNodeModified();
                node.IsFrozen = true;
                node.UpdateValue(new UpdateValueParams("IsVisible", "false"));
            });

            Assert.IsNotNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void RunningTheGraphKeepsTheRecord()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            RunCurrentModel();

            Assert.IsNotNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void CustomNodeDefinitionUpdateKeepsTheRecord()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            ((HomeWorkspaceModel)Workspace).MarkNodesAsModifiedAndRequestRun(new[] { node }, forceExecute: true);

            Assert.IsNotNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void ChangeFromOutsideTheGraphKeepsTheRecordButStillMarksTheNodeModified()
        {
            // How a File From Path node reports its file changing on disk.
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            var modifiedCount = 0;
            node.Modified += _ => modifiedCount++;

            node.OnNodeModifiedByExternalChange(forceExecute: true);

            Assert.AreEqual(1, modifiedCount, "The node is still reported modified, so it runs again.");
            Assert.IsNotNull(node.AIChange, "Nobody edited the node, so it keeps its record.");
            Assert.IsFalse(node.IsExternalChangeInProgress);

            // A person's edit afterwards still clears it.
            node.OnNodeModified();
            Assert.IsNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void ChangeFromOutsideTheGraphIsSeenOnlyOnTheThreadReportingIt()
        {
            var node = AddNumberNode();
            var seenOnReportingThread = false;
            var seenOnAnotherThread = true;
            Action<NodeModel> listener = n =>
            {
                seenOnReportingThread = n.IsExternalChangeInProgress;
                // Like a second file-watcher callback, or a person's edit on the UI thread, at the same moment.
                seenOnAnotherThread = Task.Run(() => n.IsExternalChangeInProgress).Result;
            };
            node.Modified += listener;

            node.OnNodeModifiedByExternalChange(forceExecute: true);
            node.Modified -= listener;

            Assert.IsTrue(seenOnReportingThread);
            Assert.IsFalse(seenOnAnotherThread, "Another thread must see a person's edit as an edit.");
            Assert.IsFalse(node.IsExternalChangeInProgress);
        }

        [Test]
        [Category("UnitTests")]
        public void ChangeFromOutsideTheGraphReportedInsideAnotherDoesNotEndItEarly()
        {
            var outer = AddNumberNode();
            var inner = AddNumberNode();
            Workspace.RecordAINodeChange(outer.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Workspace.RecordAINodeChange(inner.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            var outerStillReported = false;
            Action<NodeModel> listener = _ =>
            {
                inner.OnNodeModifiedByExternalChange(forceExecute: true);
                outerStillReported = outer.IsExternalChangeInProgress;
            };
            outer.Modified += listener;

            outer.OnNodeModifiedByExternalChange(forceExecute: true);
            outer.Modified -= listener;

            Assert.IsTrue(outerStillReported);
            Assert.IsNotNull(outer.AIChange);
            Assert.IsNotNull(inner.AIChange);
            Assert.IsFalse(outer.IsExternalChangeInProgress);
            Assert.IsFalse(inner.IsExternalChangeInProgress);
        }

        [Test]
        [Category("UnitTests")]
        public void ChangeFromOutsideTheGraphKeepsTheRecordOfAFrozenNode()
        {
            var node = AddNumberNode();
            AsAIEdit(() => node.IsFrozen = true);
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Frozen", "off", "on");

            node.OnNodeModifiedByExternalChange(forceExecute: true);
            Assert.IsNotNull(node.AIChange);

            node.OnNodeModified();
            Assert.IsNull(node.AIChange, "A person's edit to the frozen node still clears it.");
        }

        [Test]
        [Category("UnitTests")]
        public void PersonFreezingOrEditingAFrozenNodeClearsItsRecord()
        {
            var frozenByPerson = AddNumberNode();
            Workspace.RecordAINodeChange(frozenByPerson.GUID, AIChangeKind.Placed, TurnA);
            frozenByPerson.IsFrozen = true;
            Assert.IsNull(frozenByPerson.AIChange, "Freezing is a person's edit.");

            var editedWhileFrozen = AddNumberNode();
            AsAIEdit(() => editedWhileFrozen.IsFrozen = true);
            Workspace.RecordAINodeChange(editedWhileFrozen.GUID, AIChangeKind.Modified, TurnA, "Frozen", "off", "on");
            editedWhileFrozen.OnNodeModified();
            Assert.IsNull(editedWhileFrozen.AIChange, "Frozen nodes do not raise Modified; the edit still counts.");
        }

        [Test]
        [Category("UnitTests")]
        public void PersonChangingTheAssistantsPreviewChangeClearsTheRecord()
        {
            var node = AddNumberNode();
            AsAIEdit(() => node.UpdateValue(new UpdateValueParams("IsVisible", "false")));
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Preview", "on", "off");
            Assert.IsNotNull(node.AIChange);

            node.UpdateValue(new UpdateValueParams("IsVisible", "true"));

            Assert.IsNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void AssigningTheSameNameKeepsTheRecordButRenamingClearsIt()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            node.Name = node.Name;
            Assert.IsNotNull(node.AIChange, "Re-assigning the same name is not an edit.");

            node.Name = node.Name + " renamed";
            Assert.IsNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void UndoClearsTheNodeRecordButNotTheTurnsHistory()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            var undoXml = node.Serialize(new XmlDocument(), SaveContext.Undo);
            StringAssert.DoesNotContain("AIChange", undoXml.OuterXml);
            StringAssert.DoesNotContain(TurnA, undoXml.OuterXml);

            Workspace.ReloadModel(undoXml);

            Assert.IsNull(node.AIChange);
            CollectionAssert.AreEqual(new[] { node.GUID }, Workspace.GetAITurnSummary(TurnA).NodeIds);
        }

        [Test]
        [Category("UnitTests")]
        public void UndoThatMovesAConnectionsStartClearsTheRecordOfTheNodeAtItsEnd()
        {
            // Undoing the deletion of an inline Watch puts a connection's start back this way, without
            // raising Modified on the node at its end.
            var first = AddNumberNode();
            var second = AddNumberNode();
            var end = new WatchNode();
            Workspace.AddAndRegisterNode(end, false);
            var connector = ConnectorModel.Make(first, end, 0, 0);
            Assert.IsNotNull(connector);

            var undoXml = connector.Serialize(new XmlDocument(), SaveContext.Undo);
            Assert.IsTrue(connector.TryUpdateStartPort(second.OutPorts[0], notifyEndNodeModified: false));
            Workspace.RecordAINodeChange(end.GUID, AIChangeKind.Modified, TurnA, "Input", "first", "second");

            Workspace.ReloadModel(undoXml);

            Assert.AreSame(first.OutPorts[0], connector.Start, "Undo puts the connection's start back.");
            Assert.IsNull(end.AIChange);
            CollectionAssert.AreEqual(new[] { end.GUID }, Workspace.GetAITurnSummary(TurnA).NodeIds,
                "The turn's own history is kept.");
        }

        [Test]
        [Category("UnitTests")]
        public void UndoThatLeavesAConnectionsStartAloneKeepsTheRecordOfTheNodeAtItsEnd()
        {
            var start = AddNumberNode();
            var end = new WatchNode();
            Workspace.AddAndRegisterNode(end, false);
            var connector = ConnectorModel.Make(start, end, 0, 0);
            Assert.IsNotNull(connector);
            Workspace.RecordAINodeChange(end.GUID, AIChangeKind.Modified, TurnA, "Input", null, "start");

            Workspace.ReloadModel(connector.Serialize(new XmlDocument(), SaveContext.Undo));

            Assert.AreSame(start.OutPorts[0], connector.Start);
            Assert.IsNotNull(end.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void PersonDeletingAnInlineWatchClearsTheRecordOfTheNodeItFed()
        {
            var (before, watch, after) = AddChainThroughInlineWatch();
            Workspace.RecordAINodeChange(after.GUID, AIChangeKind.Modified, TurnA, "Input", null, "Watch");

            Workspace.RecordAndDeleteModels(new List<ModelBase> { watch });

            Assert.AreSame(before.OutPorts[0], after.InPorts[0].Connectors.Single().Start,
                "The node is rewired past the deleted Watch.");
            Assert.IsNull(after.AIChange, "Same as undoing or redoing the deletion.");
            CollectionAssert.AreEqual(new[] { after.GUID }, Workspace.GetAITurnSummary(TurnA).NodeIds,
                "The turn's own history is kept.");
        }

        [Test]
        [Category("UnitTests")]
        public void AIDeletingAnInlineWatchKeepsTheRecordOfTheNodeItFed()
        {
            var (_, watch, after) = AddChainThroughInlineWatch();
            Workspace.RecordAINodeChange(after.GUID, AIChangeKind.Modified, TurnA, "Input", null, "Watch");

            AsAIEdit(() => Workspace.RecordAndDeleteModels(new List<ModelBase> { watch }));

            Assert.IsNotNull(after.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void DeletingAnInlineWatchKeepsTheRecordOfTheNodeBeforeIt()
        {
            // The rewire raises IsFrozen on this node, although nobody froze it.
            var (before, watch, _) = AddChainThroughInlineWatch();
            Workspace.RecordAINodeChange(before.GUID, AIChangeKind.Placed, TurnA);

            Workspace.RecordAndDeleteModels(new List<ModelBase> { watch });

            Assert.IsNotNull(before.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void RefreshingTheFrozenStateKeepsTheRecordButFreezingStillClearsIt()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            var announced = new List<string>();
            node.PropertyChanged += (_, e) => announced.Add(e.PropertyName);

            // Raises IsFrozen even though nothing was frozen.
            node.ComputeUpstreamOnDownstreamNodes();

            CollectionAssert.Contains(announced, nameof(NodeModel.IsFrozen), "The frozen look is still refreshed.");
            Assert.IsNotNull(node.AIChange, "Nobody froze the node.");
            Assert.IsFalse(node.IsUpstreamCacheRefreshInProgress);

            node.IsFrozen = true;

            Assert.IsNull(node.AIChange, "Freezing is still a person's edit.");
        }

        [Test]
        [Category("UnitTests")]
        public void DefineDataSwitchingBetweenListAndSingleValueWhileRunningKeepsTheRecord()
        {
            // Automatic mode flips IsList itself when the input switches between single value and list.
            var node = AddNode(new DefineDataNode());
            Assert.IsTrue(node.IsAutoMode);
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            var wasList = node.IsList;
            var modifiedCount = 0;
            node.Modified += _ => modifiedCount++;

            ReportRunResultToDefineData(node, isValid: true, updateList: true);

            Assert.AreNotEqual(wasList, node.IsList, "The node switched between list and single value.");
            Assert.AreEqual(1, modifiedCount, "The node is still reported modified, so it runs again.");
            Assert.IsNotNull(node.AIChange, "Nobody edited the node, so it keeps its record.");

            // A person's edit still clears it.
            node.IsList = wasList;
            Assert.IsNull(node.AIChange);
        }

        /// <summary>
        /// Calls DefineData's data bridge callback, as the engine does after a run.
        /// </summary>
        private static void ReportRunResultToDefineData(DefineDataNode node, bool isValid, bool updateList)
        {
            var callback = typeof(DefineDataNode).GetMethod("DataBridgeCallback", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(callback, "DefineData's data bridge callback was not found.");

            callback.Invoke(node, new object[] { (isValid, updateList, (DSCore.Data.DataNodeDynamoType)null) });
        }

        #endregion

        #region AI edit scope

        [Test]
        [Category("UnitTests")]
        public void AIEditScopesNestAndDisposingTwiceIsSafe()
        {
            var outer = Workspace.BeginAIEdit();
            var inner = Workspace.BeginAIEdit();

            inner.Dispose();
            inner.Dispose();
            Assert.IsTrue(Workspace.IsAIEditInProgress);

            outer.Dispose();
            Assert.IsFalse(Workspace.IsAIEditInProgress);
        }

        [Test]
        [Category("UnitTests")]
        public void AIEditEndsWhenTheEditFails()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            Assert.Throws<InvalidOperationException>(() => AsAIEdit(() => throw new InvalidOperationException()));

            Assert.IsFalse(Workspace.IsAIEditInProgress);
            node.OnNodeModified();
            Assert.IsNull(node.AIChange);
        }

        [Test]
        [Category("UnitTests")]
        public void AIEditFlagCannotBeSet()
        {
            var property = typeof(WorkspaceModel).GetProperty(nameof(WorkspaceModel.IsAIEditInProgress));

            Assert.IsFalse(property.CanWrite);
            Assert.IsNull(property.GetSetMethod(nonPublic: true));
        }

        [Test]
        [Category("UnitTests")]
        public void EachOutermostAIEditGetsItsOwnNumber()
        {
            Assert.AreEqual(0, Workspace.CurrentAIEdit, "No AI edit open");

            int first;
            using (Workspace.BeginAIEdit())
            {
                first = Workspace.CurrentAIEdit;
                Assert.AreNotEqual(0, first);
                using (Workspace.BeginAIEdit())
                {
                    Assert.AreEqual(first, Workspace.CurrentAIEdit, "A nested scope is part of the outer AI edit.");
                }
                Assert.AreEqual(first, Workspace.CurrentAIEdit);
            }
            Assert.AreEqual(0, Workspace.CurrentAIEdit);

            using (Workspace.BeginAIEdit())
            {
                Assert.AreNotEqual(0, Workspace.CurrentAIEdit);
                Assert.AreNotEqual(first, Workspace.CurrentAIEdit, "The next AI edit gets a new number.");
            }
        }

        #endregion

        #region Starting a turn (DYN-11002)

        [Test]
        [Category("UnitTests")]
        public void StartingATurnClearsEarlierTurnsRecordsButKeepsTheirHistory()
        {
            var placed = AddNumberNode();
            var modified = AddNumberNode();
            Workspace.RecordAINodeChange(placed.GUID, AIChangeKind.Placed, TurnA);
            Workspace.RecordAINodeChange(modified.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            Workspace.StartAITurn(TurnB);

            Assert.IsNull(placed.AIChange);
            Assert.IsNull(modified.AIChange);
            CollectionAssert.AreEquivalent(new[] { placed.GUID, modified.GUID }, Workspace.GetAITurnSummary(TurnA).NodeIds,
                "Turn A's own history is kept.");
        }

        [Test]
        [Category("UnitTests")]
        public void StartingATurnKeepsTheRecordsThatTurnAlreadyMade()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            Workspace.StartAITurn(TurnA);

            Assert.AreEqual(TurnA, node.AIChange?.TurnId);
        }

        [Test]
        [Category("UnitTests")]
        public void StartingATurnThatChangesNothingRecordsNoTurn()
        {
            Workspace.StartAITurn(TurnA);

            Assert.IsNull(Workspace.GetAITurnSummary(TurnA));
            CollectionAssert.IsEmpty(Workspace.GetAITurnSummaries());

            // Turn numbers count only turns that changed something
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnB);
            Assert.AreEqual(1, node.AIChange.TurnNumber);
        }

        [Test]
        [Category("UnitTests")]
        public void ChangeInATurnThatWasNotStartedKeepsEarlierRecords()
        {
            // An ungrouped DynamoMCP edit has its own turn and must not clear earlier records
            var earlier = AddNumberNode();
            var later = AddNumberNode();
            Workspace.RecordAINodeChange(earlier.GUID, AIChangeKind.Placed, TurnA);

            Workspace.RecordAINodeChange(later.GUID, AIChangeKind.Placed, "call-1");

            Assert.AreEqual(TurnA, earlier.AIChange?.TurnId);
            Assert.AreEqual("call-1", later.AIChange?.TurnId);
        }

        [Test]
        [Category("UnitTests")]
        public void RecordClearedByANewTurnIsNotBroughtBackWhenThatTurnNetsToNothing()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            Workspace.StartAITurn(TurnB);
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "2", "3");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "3", "2");

            Assert.IsNull(node.AIChange, "Turn A's cleared record must not return.");
        }

        [Test]
        [Category("UnitTests")]
        public void StartingATurnThatAlreadyRecordedChangesNeverBringsBackAnEarlierTurnsRecord()
        {
            // Turn B records changes before it is started (e.g. its first start failed and was retried)
            var node = AddNumberNode();
            var other = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "2", "3");
            Workspace.RecordAINodeChange(other.GUID, AIChangeKind.Placed, TurnB);

            Workspace.StartAITurn(TurnB);
            Assert.AreEqual(TurnB, node.AIChange?.TurnId, "Turn B keeps its own records.");
            Assert.AreEqual(TurnB, other.AIChange?.TurnId);

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnB, "Value", "3", "2");

            Assert.IsNull(node.AIChange, "Turn A's record, gone once turn B started, must not come back.");
            CollectionAssert.AreEqual(new[] { node.GUID }, Workspace.GetAITurnSummary(TurnA).NodeIds, "Turn A keeps its history.");
            CollectionAssert.AreEqual(new[] { other.GUID }, Workspace.GetAITurnSummary(TurnB).NodeIds, "Turn B keeps its history.");
        }

        [Test]
        [Category("UnitTests")]
        public void LateChangeFromAnEarlierTurnNeverBringsBackARecordClearedByANewTurn()
        {
            // Turn A takes the node over from an older turn, then a late call for A arrives after B started
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, "turn-older", "Value", "1", "2");
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "2", "3");

            Workspace.StartAITurn(TurnB);
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "3", "2");

            Assert.IsNull(node.AIChange, "The older turn's record, cleared when turn B started, must not come back.");
        }

        [Test]
        [Category("UnitTests")]
        public void StartingATurnInsideItsAIEditClearsEarlierTurnsRecords()
        {
            // DynamoMCP starts a turn at its first recorded change, inside that turn's BeginAIEdit scope
            var earlier = AddNumberNode();
            var placed = AddNumberNode();
            Workspace.RecordAINodeChange(earlier.GUID, AIChangeKind.Placed, TurnA);

            AsAIEdit(() =>
            {
                Workspace.StartAITurn(TurnB);
                Workspace.RecordAINodeChange(placed.GUID, AIChangeKind.Placed, TurnB);
            });

            Assert.IsNull(earlier.AIChange);
            Assert.AreEqual(TurnB, placed.AIChange?.TurnId);
        }

        [Test]
        [Category("UnitTests")]
        public void StartingATurnWithoutATurnIdIsRejected()
        {
            Assert.Throws<ArgumentException>(() => Workspace.StartAITurn(null));
            Assert.Throws<ArgumentException>(() => Workspace.StartAITurn(string.Empty));
        }

        [Test]
        [Category("UnitTests")]
        public void StartingATurnIsNotAnUndoStep()
        {
            var node = AddNumberNode();
            using (Workspace.UndoRecorder.BeginActionGroup())
            {
                Workspace.UndoRecorder.RecordCreationForUndo(node);
            }
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);

            Workspace.StartAITurn(TurnB);

            // One undo must undo the node's creation, not the start of the turn
            Workspace.UndoRecorder.Undo();
            CollectionAssert.DoesNotContain(Workspace.Nodes, node);
            Assert.IsFalse(Workspace.UndoRecorder.CanUndo);
        }

        #endregion

        #region Never saved, never unsaved

        [Test]
        [Category("UnitTests")]
        public void RecordingAndClearingNeverMarkTheGraphUnsaved()
        {
            var node = AddNumberNode();
            Workspace.HasUnsavedChanges = false;

            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            Workspace.RecordAINodeDeleted(node.GUID, TurnA);
            Workspace.RecordAIConnectorRemoved(Guid.NewGuid(), 0, Guid.NewGuid(), 0, TurnA);
            Assert.IsFalse(Workspace.HasUnsavedChanges);

            Workspace.ClearAIChanges();
            Assert.IsFalse(Workspace.HasUnsavedChanges);
        }

        [Test]
        [Category("UnitTests")]
        public void StartingATurnNeverMarksTheGraphUnsaved()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA);
            Workspace.HasUnsavedChanges = false;

            Workspace.StartAITurn(TurnB);

            Assert.IsNull(node.AIChange);
            Assert.IsFalse(Workspace.HasUnsavedChanges);
        }

        [Test]
        [Category("UnitTests")]
        public void RecordIsNotWrittenToTheGraphFile()
        {
            var node = AddNumberNode();
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            var json = Workspace.ToJson(CurrentDynamoModel.EngineController);

            StringAssert.DoesNotContain("AIChange", json);
            StringAssert.DoesNotContain("IsRecentlyModifiedByAI", json);
            StringAssert.DoesNotContain("IsAIEditInProgress", json);
            StringAssert.DoesNotContain(TurnA, json);

            Assert.IsNotNull(typeof(NodeModel).GetProperty(nameof(NodeModel.AIChange)).GetCustomAttribute<JsonIgnoreAttribute>());
            Assert.IsNotNull(typeof(NodeModel).GetProperty(nameof(NodeModel.IsRecentlyModifiedByAI)).GetCustomAttribute<JsonIgnoreAttribute>());
            Assert.IsNotNull(typeof(WorkspaceModel).GetProperty(nameof(WorkspaceModel.IsAIEditInProgress)).GetCustomAttribute<JsonIgnoreAttribute>());
        }

        #endregion

        #region Undoing a turn

        /// <summary>
        /// Runs a turn as DynamoMCP does: one undo group holding its edits, inside a BeginAIEdit
        /// scope, with the changes recorded before the group closes.
        /// </summary>
        private void AsAITurn(Action edit)
        {
            using (Workspace.BeginUndoActionGroup())
            using (Workspace.BeginAIEdit())
            {
                edit();
            }
        }

        /// <summary>Sets a number node's value through an undoable command.</summary>
        private void SetValue(NodeModel node, string value)
        {
            CurrentDynamoModel.ExecuteCommand(new DynamoModel.UpdateModelValueCommand(node.GUID, "Value", value));
        }

        private void Undo()
        {
            CurrentDynamoModel.ExecuteCommand(new DynamoModel.UndoRedoCommand(DynamoModel.UndoRedoCommand.Operation.Undo));
        }

        private void Redo()
        {
            CurrentDynamoModel.ExecuteCommand(new DynamoModel.UndoRedoCommand(DynamoModel.UndoRedoCommand.Operation.Redo));
        }

        [Test]
        [Category("UnitTests")]
        public void TurnRecordedInsideItsUndoGroupCanBeUndone()
        {
            var node = (DoubleInput)AddNumberNode();
            SetValue(node, "1");

            AsAITurn(() =>
            {
                SetValue(node, "2");
                Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            });

            Assert.IsTrue(Workspace.CanUndoAITurn(TurnA));
            Assert.IsFalse(Workspace.CanUndoAITurn(TurnB), "Another turn's undo step is not this one.");

            Undo();

            Assert.AreEqual("1", node.Value);
            Assert.IsNull(node.AIChange, "Undo counts as the person touching the node.");
        }

        [Test]
        [Category("UnitTests")]
        public void TurnRecordedOutsideAnUndoGroupCannotBeUndone()
        {
            var node = AddNumberNode();

            using (Workspace.BeginAIEdit())
            {
                SetValue(node, "2");
            }
            Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");

            Assert.IsTrue(Workspace.CanUndo);
            Assert.IsFalse(Workspace.CanUndoAITurn(TurnA), "Nothing ties the undo step to the turn.");
        }

        [Test]
        [Category("UnitTests")]
        public void TurnCannotBeUndoneOnceSomethingElseIsRecordedForUndo()
        {
            var node = AddNumberNode();
            var other = AddNumberNode();

            AsAITurn(() =>
            {
                SetValue(node, "2");
                Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            });
            SetValue(other, "5");

            Assert.IsFalse(Workspace.CanUndoAITurn(TurnA), "Undo would revert the later edit, not the turn.");
        }

        [Test]
        [Category("UnitTests")]
        public void UndoGroupHoldingTwoTurnsBelongsToNeither()
        {
            var node = AddNumberNode();
            var other = AddNumberNode();

            AsAITurn(() =>
            {
                SetValue(node, "2");
                Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
                SetValue(other, "3");
                Workspace.RecordAINodeChange(other.GUID, AIChangeKind.Modified, TurnB, "Value", "1", "3");
            });

            Assert.IsFalse(Workspace.CanUndoAITurn(TurnA));
            Assert.IsFalse(Workspace.CanUndoAITurn(TurnB));
        }

        [Test]
        [Category("UnitTests")]
        public void TurnStaysUndoableAcrossUndoAndRedo()
        {
            var node = AddNumberNode();

            AsAITurn(() =>
            {
                SetValue(node, "2");
                Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "2");
            });

            Undo();
            Assert.IsFalse(Workspace.CanUndoAITurn(TurnA), "The turn is on the redo stack now.");

            Redo();
            Assert.IsTrue(Workspace.CanUndoAITurn(TurnA));
        }

        [Test]
        [Category("UnitTests")]
        public void UndoGroupWithNothingToUndoNamesNoTurn()
        {
            var node = AddNumberNode();
            SetValue(node, "1");

            // A turn that only records, without editing, leaves no undo step of its own
            AsAITurn(() => Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Placed, TurnA));

            Assert.IsTrue(Workspace.CanUndo);
            Assert.IsFalse(Workspace.CanUndoAITurn(TurnA), "The undo step on top is the earlier edit.");
        }

        [Test]
        [Category("UnitTests")]
        public void ManualEditInsideOpenUndoGroupSplitsTheAIsEditsAroundIt()
        {
            var node = (DoubleInput)AddNumberNode();
            var other = (DoubleInput)AddNumberNode();
            SetValue(node, "1");
            SetValue(other, "1");

            using (Workspace.BeginUndoActionGroup())
            {
                using (Workspace.BeginAIEdit())
                {
                    SetValue(node, "2");
                    SetValue(node, "3");
                    Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "1", "3");
                }

                SetValue(other, "5");
                Assert.IsTrue(Workspace.IsUndoActionGroupOpen, "The person's edit leaves the AI group open.");

                using (Workspace.BeginAIEdit())
                {
                    SetValue(node, "4");
                    SetValue(node, "6");
                    Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "3", "6");
                }
            }

            Assert.IsFalse(Workspace.CanUndoAITurn(TurnA), "A split turn is not one undo step.");
            Assert.IsTrue(Workspace.IsAITurnSplit(TurnA));

            Undo();
            Assert.AreEqual("3", node.Value, "The AI's edits after the person's edit are one step.");
            Assert.AreEqual("5", other.Value);

            Undo();
            Assert.AreEqual("1", other.Value, "The person's edit is its own step.");
            Assert.AreEqual("3", node.Value);

            Undo();
            Assert.AreEqual("1", node.Value, "The AI's edits before the person's edit are one step.");
        }

        [Test]
        [Category("UnitTests")]
        public void NodePlacedWhileUndoGroupIsStillOpenIsUndoneOnItsOwn()
        {
            var node = (DoubleInput)AddNumberNode();
            SetValue(node, "1");

            var group = Workspace.BeginUndoActionGroup();
            using (Workspace.BeginAIEdit())
            {
                SetValue(node, "2");
                SetValue(node, "3");
            }

            // The Assistant is stopped without closing its group, and the person places a node
            var placed = new DoubleInput();
            CurrentDynamoModel.ExecuteCommand(new DynamoModel.CreateNodeCommand(placed, 0, 0, false, false));
            Assert.IsTrue(Workspace.Nodes.Contains(placed));

            Assert.IsTrue(Workspace.IsUndoActionGroupOpen);
            Assert.IsTrue(Workspace.CanUndo);

            Undo();

            Assert.IsFalse(Workspace.Nodes.Contains(placed), "The placed node is undone.");
            Assert.AreEqual("3", node.Value, "The AI's edits are not undone with it.");
            Assert.IsTrue(Workspace.IsUndoActionGroupOpen);

            Undo();
            Assert.AreEqual("1", node.Value, "The AI's edits are one undo step.");

            Assert.DoesNotThrow(() => group.Dispose());
        }

        [Test]
        [Category("UnitTests")]
        public void TurnRecordedOnlyAfterThePersonsEditIsStillSplit()
        {
            var node = (DoubleInput)AddNumberNode();
            var other = (DoubleInput)AddNumberNode();

            using (Workspace.BeginUndoActionGroup())
            {
                using (Workspace.BeginAIEdit())
                {
                    SetValue(node, "2");
                }

                SetValue(other, "5");

                using (Workspace.BeginAIEdit())
                {
                    SetValue(node, "3");
                    Workspace.RecordAINodeChange(node.GUID, AIChangeKind.Modified, TurnA, "Value", "0", "3");
                }
            }

            Assert.IsFalse(Workspace.CanUndoAITurn(TurnA), "Undo would revert only the part after the person's edit.");
            Assert.IsTrue(Workspace.IsAITurnSplit(TurnA));
        }

        [Test]
        [Category("UnitTests")]
        public void UndoIsAvailableWhileUndoGroupIsOpenOnceAIEditEnds()
        {
            var node = (DoubleInput)AddNumberNode();
            SetValue(node, "1");

            var group = Workspace.BeginUndoActionGroup();
            using (Workspace.BeginAIEdit())
            {
                SetValue(node, "2");
                Assert.IsFalse(Workspace.CanUndo, "Undo waits for the AI edit in progress.");
            }

            Assert.IsTrue(Workspace.CanUndo);

            Undo();

            Assert.AreEqual("1", node.Value);
            Assert.IsTrue(Workspace.IsUndoActionGroupOpen);

            group.Dispose();
            Assert.IsFalse(Workspace.IsUndoActionGroupOpen);
            Assert.DoesNotThrow(() => group.Dispose());
        }

        #endregion
    }
}
