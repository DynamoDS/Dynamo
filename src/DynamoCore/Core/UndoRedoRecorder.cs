using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Dynamo.Graph;
using Dynamo.Graph.Connectors;
using Dynamo.Graph.Nodes;
using Dynamo.Graph.Workspaces;
using Dynamo.Logging;

namespace Dynamo.Core
{
    /// <summary>
    /// An instance of UndoRedoRecorder is owned by an "undo client" object. In 
    /// the context of Dynamo, the undo client is "Workspace". The undo recorder 
    /// calls into the owning undo client in an undo/redo operation, causing the 
    /// client to delete, reload or create the corresponding model. To qualify
    /// as an undo client, a class must implement this interface.
    /// </summary>
    internal interface IUndoRedoRecorderClient
    {
        /// <summary>
        /// UndoRedoRecorder calls this method to delete a model in the client.
        /// </summary>
        /// <param name="modelData">The data representing the model to be 
        /// deleted. It is important that this element contains identifiable 
        /// information so that the corresponding model can be located in the 
        /// client for deletion.
        /// </param>
        void DeleteModel(XmlElement modelData);

        /// <summary>
        /// UndoRedoRecorder calls this method to request the client to reload 
        /// a given model by giving its data.
        /// </summary>
        /// <param name="modelData">The xml data from which the corresponding 
        /// model can be reloaded from.</param>
        void ReloadModel(XmlElement modelData);

        /// <summary>
        /// UndoRedoRecorder calls this method to request a model to be created.
        /// </summary>
        /// <param name="modelData">The xml data from which the corresponding 
        ///     model can be re-created from.</param>
        void CreateModel(XmlElement modelData);

        /// <summary>
        /// UndoRedoRecorder calls this method to retrieve the up-to-date 
        /// instance of the model before any undo/redo operation modifies the 
        /// model. The up-to-date information of the model is important so that
        /// an undo operation can be redone (repopulated with the up-to-date 
        /// data before the undo operation happens).
        /// </summary>
        /// <param name="modelData">The xml data representing the model which 
        /// UndoRedoRecorder requires for serialization purposes.</param>
        /// <returns>Returns the model that modelData corresponds to.</returns>
        ModelBase GetModelForElement(XmlElement modelData);

        /// <summary>
        /// Notifies the UI that the undo/redo state has changed so that undo/redo buttons can be enabled/disabled.
        /// </summary>
        void UpdateUndoRedoStack();

        /// <summary>
        /// UndoRedoRecorder calls this method right after recording a fresh user
        /// modification (e.g. a node/note/group being moved or resized) so the
        /// client can mark itself as having unsaved changes. Not called during
        /// undo/redo replay itself, which goes through DeleteModel/CreateModel/
        /// ReloadModel instead.
        /// </summary>
        void MarkAsModified();
    }

    internal class UndoRedoRecorder : LogSourceBase
    {
        #region Private Class Data Members

        public enum UserAction
        {
            Creation,
            Modification,
            Deletion
        }

        private const string UserActionAttrib = "UserAction";
        private const string ActionGroup = "ActionGroup";
        private const string AffectsSavedStateAttrib = "AffectsSavedState";
        private const string AITurnAttrib = "AITurn";
        private const string OtherEditsAttrib = "HasOtherEdits";
        private const string AITurnIdAttrib = "AITurnId";

        /// <summary>
        /// An AI edit whose turn is unknown.
        /// </summary>
        internal const string UnknownAITurn = "*";

        private readonly IUndoRedoRecorderClient undoClient;
        private readonly XmlDocument document = new XmlDocument();
        private XmlElement currentActionGroup;
        private readonly Stack<XmlElement> undoStack;
        private readonly Stack<XmlElement> redoStack;
        private HashSet<Guid> offTrackModels;

        // Nesting depth of coalescing scopes (see BeginCoalescingScope), and the undo stack
        // depth at which the outermost one was opened. Every action group above that mark was
        // pushed by an operation that ran inside the scope, and the whole run of them is
        // merged into a single group when the scope closes.
        private int coalescingDepth;
        private int coalescingStackMark;

        // The AI Assistant turn that recorded into the open coalescing scope (see
        // TagCoalescingScopeWithAITurn), or null. Empty when more than one turn did: the group the
        // scope leaves then holds several turns' edits and belongs to none of them.
        private string coalescingAITurnId;

        #endregion

        #region Public Class Operational Methods

        /// <summary>
        /// The AI turn of the edits being recorded, or null for a person's.
        /// </summary>
        internal Func<string> CurrentAITurn { get; set; }

        /// <summary>
        /// Called with each fresh recording, not during undo or redo. The model is null for a connector removed by a node modification.
        /// </summary>
        internal Action<ModelBase, UserAction, XmlElement> ActionRecorded { get; set; }

        public UndoRedoRecorder(IUndoRedoRecorderClient undoClient)
        {
            if (null == undoClient)
                throw new ArgumentNullException("undoClient");

            // A single instance of UndoRedoRecorder serves a single undo client
            // object, which implements IUndoRedoRecorderClient interface. See 
            // the definition of IUndoRedoRecorderClient for more information.
            // 
            this.undoClient = undoClient;

            undoStack = new Stack<XmlElement>();
            redoStack = new Stack<XmlElement>();
        }

        /// <summary>
        /// <para>For a series of actions to be recorded for undo, an "action 
        /// group" needs to be opened. An action group is the smallest unit in 
        /// which undo or redo can be done. For example, dragging a set of nodes 
        /// on the UI results in those nodes getting recorded in a single action 
        /// group, when undo is done, the set of recorded nodes get reverted in 
        /// one undo command.</para>
        /// <para>It is mandatory for the caller of this method to call 
        /// EndActionGroup when the undo recording is done for the current 
        /// action group. Failing to do so will result in the recorder
        /// being stuck in an invalid state.</para>
        /// </summary>
        public IDisposable BeginActionGroup()
        {
            bool isRoot = currentActionGroup == null;
            //if its not root, then we are already in an action group, so we should reuse that one and just return a disposable that does nothing on dispose
            //this allows us to have nested "action" groups by flattening them into the parent groups.
            if (isRoot)
            {
                currentActionGroup = document.CreateElement(ActionGroup);
            }
            return new ActionGroupDisposable(this, isRoot);
        }

        /// <summary>
        /// Call this method to close the currently opened action group, wrapping 
        /// all recorded actions as part of the group. Actions in an action group
        /// get undone/redone at one go with a single undo/redo command.
        /// </summary>
        private void EndActionGroup()
        {
            if (null == currentActionGroup)
                throw new InvalidOperationException("No open group to end");

            // If there wasn't anything recorded between BeginActionGroup and 
            // the corresponding EndActionGroup method, then the action group 
            // is discarded.
            if (currentActionGroup.HasChildNodes)
            {
                TagWithAITurn(currentActionGroup);
                undoStack.Push(currentActionGroup);
            }

            currentActionGroup = null;
            undoClient.UpdateUndoRedoStack();
        }

        /// <summary>
        /// Opens a coalescing scope, in which operations record exactly as they do outside one
        /// -- each opening and closing its own action group -- and every action group that
        /// reaches the undo stack while the scope is open is merged into a single group when
        /// the outermost scope closes, so the whole batch is reverted by a single undo.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Merging on close, rather than holding one action group open for the duration, is
        /// what keeps the existing recording paths intact. Several of them push an action group
        /// and later pop it back off to re-form it -- ModelModificationUndoHelper when a
        /// modification turns out to have changed connectors, connector reconnection in
        /// WorkspaceModel.RecordModelsForUndo, and CodeBlockEditor.CommitChanges -- which only
        /// works while their own group actually reaches the stack. Recording a whole batch into
        /// one long-lived group would also collapse separate actions on the same model into
        /// whichever was recorded first (see RecordActionInternal), losing for instance the
        /// deletion in a batch that modified a model and then deleted it.
        /// </para>
        /// <para>
        /// Undo and redo are unavailable while a scope is open, since either would move a group
        /// that is about to be merged. They no-op rather than throw, and the owning workspace
        /// reports CanUndo and CanRedo as false, so UI bound to them disables itself.
        /// </para>
        /// </remarks>
        /// <returns>An object that closes the scope when disposed.</returns>
        internal IDisposable BeginCoalescingScope()
        {
            if (coalescingDepth == 0)
            {
                coalescingStackMark = undoStack.Count;
                coalescingAITurnId = null;
            }

            coalescingDepth++;
            return new CoalescingScopeDisposable(this);
        }

        /// <summary>
        /// Closes one level of coalescing scope, merging what the scope recorded once the
        /// outermost level closes.
        /// </summary>
        private void EndCoalescingScope()
        {
            if (coalescingDepth == 0)
                throw new InvalidOperationException("No open coalescing scope to end");

            coalescingDepth--;
            if (coalescingDepth > 0)
                return; // Inner scope; only the outermost one merges.

            // Fewer than two groups above the mark leaves nothing to merge: the scope either
            // recorded nothing at all, or produced a single group that is already one undo
            // step. The stack can also sit below the mark, when a path inside the scope popped
            // groups that predate it.
            if (undoStack.Count - coalescingStackMark >= 2)
            {
                MergeActionGroupsAbove(coalescingStackMark);
            }

            // The scope's single group now sits on top, if it recorded anything
            if (!string.IsNullOrEmpty(coalescingAITurnId) && undoStack.Count > coalescingStackMark)
            {
                undoStack.Peek().SetAttribute(AITurnIdAttrib, coalescingAITurnId);
            }

            coalescingAITurnId = null;

            undoClient.UpdateUndoRedoStack();
        }

        /// <summary>
        /// Marks the open coalescing scope as holding an AI Assistant turn's edits, so the action
        /// group it leaves on the undo stack names the turn (see <see cref="TopActionGroupAITurnId"/>).
        /// Does nothing outside a scope. A scope more than one turn recorded into names none.
        /// </summary>
        /// <param name="turnId">Identifies the turn.</param>
        internal void TagCoalescingScopeWithAITurn(string turnId)
        {
            if (coalescingDepth == 0 || string.IsNullOrEmpty(turnId))
                return;

            if (coalescingAITurnId == null)
            {
                coalescingAITurnId = turnId;
            }
            else if (!string.Equals(coalescingAITurnId, turnId, StringComparison.Ordinal))
            {
                coalescingAITurnId = string.Empty;
            }
        }

        /// <summary>
        /// Pops every action group above the given undo stack depth and pushes back a single
        /// group holding all of their recorded actions, in the order they were recorded.
        /// </summary>
        private void MergeActionGroupsAbove(int stackMark)
        {
            // Popping yields the groups newest-first...
            var groups = new List<XmlElement>();
            while (undoStack.Count > stackMark)
            {
                groups.Add(undoStack.Pop());
            }

            var merged = document.CreateElement(ActionGroup);
            var affectsSavedState = false;
            var aiTurns = new HashSet<string>(StringComparer.Ordinal);
            var hasOtherEdits = false;

            // ...so walk them backwards, which leaves the merged actions in the order they were
            // recorded -- the order UndoActionGroup expects, and replays in reverse.
            for (int index = groups.Count - 1; index >= 0; index--)
            {
                var group = groups[index];
                if (group.GetAttribute(AffectsSavedStateAttrib) == bool.TrueString)
                    affectsSavedState = true;

                var aiTurn = group.GetAttribute(AITurnAttrib);
                if (string.IsNullOrEmpty(aiTurn))
                    hasOtherEdits = true;
                else
                    aiTurns.Add(aiTurn);
                if (group.GetAttribute(OtherEditsAttrib) == bool.TrueString)
                    hasOtherEdits = true;

                // AppendChild detaches each action from its old group, mutating the live
                // ChildNodes collection being walked, so take a copy of it up front.
                foreach (var action in group.ChildNodes.Cast<XmlNode>().ToList())
                {
                    merged.AppendChild(action);
                }
            }

            if (affectsSavedState)
                merged.SetAttribute(AffectsSavedStateAttrib, bool.TrueString);

            // A second turn counts as other edits
            if (aiTurns.Count == 1)
                merged.SetAttribute(AITurnAttrib, aiTurns.First());
            if (hasOtherEdits || aiTurns.Count > 1)
                merged.SetAttribute(OtherEditsAttrib, bool.TrueString);

            undoStack.Push(merged);
        }

        public void Undo()
        {
            if (coalescingDepth > 0)
                return; // A batch is being recorded, see BeginCoalescingScope.

            EnsureValidRecorderStates();

            if (CanUndo == false)
                return; // Nothing to be undone.

            // Before undo operation, ensure the top-most item on the undo
            // stack is pushed onto the redo stack so that the same action can 
            // be carried out when user performs a redo action.
            // 
            XmlElement topMostAction = PopActionGroupFromUndoStack();
            UndoActionGroup(topMostAction); // Perform the actual undo activities.
        }

        public void Redo()
        {
            if (coalescingDepth > 0)
                return; // A batch is being recorded, see BeginCoalescingScope.

            EnsureValidRecorderStates();

            if (CanRedo == false)
                return; // Nothing to be redone.

            // Top-most group gets moved from redo stack to undo stack.
            XmlElement topMostAction = PopActionGroupFromRedoStack();
            RedoActionGroup(topMostAction); // Perform the actual redo activities.
        }

        /// <summary>
        /// Call this method to clear the internal undo/redo stacks, effectively
        /// destroying all the recorded actions. This is desirable for example,
        /// when the workspace is cleared to be used as a clean slate for future
        /// works, causing recorded actions become irrelevant.
        /// </summary>
        public void Clear()
        {
            EnsureValidRecorderStates();
            undoStack.Clear();
            redoStack.Clear();

            // An open coalescing scope cannot keep a mark referring to a depth the stack no
            // longer has; it merges whatever gets recorded from here on instead.
            coalescingStackMark = 0;
        }

        #endregion

        #region Public Undo Recording Methods

        /// <summary>
        /// Record the given model right after it has been created. This results
        /// in a creation action to be recorded under the current action group.
        /// Undoing this action will result in the model being deleted.
        /// </summary>
        /// <param name="model">The model to be recorded.</param>
        public void RecordCreationForUndo(ModelBase model)
        {
            var recorded = RecordActionInternal(currentActionGroup,
                model, UserAction.Creation);

            currentActionGroup.SetAttribute(AffectsSavedStateAttrib, bool.TrueString);
            redoStack.Clear(); // Wipe out the redo-stack.
            NotifyActionRecorded(model, UserAction.Creation, recorded);
        }

        /// <summary>
        /// Record the given model right before it has been deleted. This 
        /// results in a deletion action to be recorded under the current action 
        /// group. Undoing this action will result in the model being created 
        /// and re-inserted into the current workspace.
        /// </summary>
        /// <param name="model">The model to be recorded.</param>
        public void RecordDeletionForUndo(ModelBase model)
        {
            var recorded = RecordActionInternal(currentActionGroup,
                model, UserAction.Deletion);

            currentActionGroup.SetAttribute(AffectsSavedStateAttrib, bool.TrueString);
            redoStack.Clear(); // Wipe out the redo-stack.
            NotifyActionRecorded(model, UserAction.Deletion, recorded);
        }

        /// <summary>
        /// Record the given model right before it is modified. This results
        /// in a modification action to be recorded under the current action
        /// group. Undoing this action will result in the model being reverted
        /// to the states that it was in before the modification took place.
        /// </summary>
        /// <param name="model">The model to be recorded.</param>
        /// <param name="markAsModified">
        /// Whether this recording represents a real content change that should mark the
        /// workspace dirty (e.g. a node/note/group drag or resize). Pass false for recordings
        /// that exist purely to make an incidental action (like a selection change) undoable,
        /// since that state is never written to the saved file (DYN-10717).
        /// </param>
        public void RecordModificationForUndo(ModelBase model, bool markAsModified = true)
        {
            var recorded = RecordActionInternal(currentActionGroup,
                model, UserAction.Modification);

            redoStack.Clear(); // Wipe out the redo-stack.

            if (markAsModified)
            {
                currentActionGroup.SetAttribute(AffectsSavedStateAttrib, bool.TrueString);
                undoClient.MarkAsModified();
            }

            NotifyActionRecorded(model, UserAction.Modification, recorded);
        }

        /// <summary>
        /// This function removes the top most item from the UndoStack. In 
        /// order to preserve continuity of both undo and redo stacks, a pop 
        /// action cannot be done when undo has unwinded some user actions, 
        /// leaving them on the redo stack. This partially helps making sure 
        /// the method is only called when the caller recognizes the most 
        /// recent item that was pushed onto the undo stack (and that it does 
        /// not accidentally pop an action that is irrelevant).
        /// </summary>
        /// <returns>Returns the XmlElement representing the action group that 
        /// is on top of the stack at the time pop is requested.</returns>
        public XmlElement PopFromUndoGroup()
        {
            if (redoStack.Count > 0)
            {
                throw new InvalidOperationException(
                    "UndoStack cannot be popped with non-empty RedoStack");
            }

            try
            {
                return PopActionGroupFromUndoStack();
            }
            catch (InvalidOperationException ex)
            {
                Log(ex);
                return null;
            }
        }
        #endregion

        #region Public Class Properties

        public bool CanUndo { get { return undoStack.Count > 0; } }
        public bool CanRedo { get { return redoStack.Count > 0; } }

        /// <summary>
        /// True while a coalescing scope is open — that is, between a
        /// <see cref="BeginCoalescingScope"/> call and the disposal of the outermost object it
        /// returned. Undo and redo are unavailable for the duration, so a caller that holds a
        /// scope open across several separate operations needs to be able to ask whether one is
        /// currently open. See
        /// <see cref="Dynamo.Graph.Workspaces.WorkspaceModel.BeginUndoActionGroup"/>.
        /// </summary>
        internal bool IsCoalescingScopeOpen { get { return coalescingDepth > 0; } }

        /// <summary>
        /// The AI Assistant turn whose edits the next undo would revert, or null if that undo step
        /// is not one turn's (see <see cref="TagCoalescingScopeWithAITurn"/>).
        /// </summary>
        internal string TopActionGroupAITurnId
        {
            get
            {
                if (undoStack.Count == 0)
                    return null;

                var turnId = undoStack.Peek().GetAttribute(AITurnIdAttrib);
                return string.IsNullOrEmpty(turnId) ? null : turnId;
            }
        }

        /// <summary>
        /// The number of action groups currently on the undo stack that actually affect
        /// what would be written to the saved file (i.e. were recorded via
        /// RecordCreationForUndo/RecordDeletionForUndo, or RecordModificationForUndo with
        /// markAsModified: true) -- action groups recorded purely to make an incidental,
        /// non-persisted action undoable (e.g. a selection change) are excluded. Used by
        /// the owning workspace to detect when Undo/Redo has returned to the exact content
        /// position it was at when last saved, so it can correctly report having no unsaved
        /// changes again (DYN-10717) instead of a one-way "dirty" flag that Undo never
        /// clears, without being fooled by undoing/redoing a non-content action group.
        /// </summary>
        internal int SavedStateAffectingUndoDepth
        {
            get { return undoStack.Count(group => group.GetAttribute(AffectsSavedStateAttrib) == bool.TrueString); }
        }

        /// <summary>
        /// Who made each undo step, newest first.
        /// </summary>
        internal IReadOnlyList<(string AITurn, bool HasOtherEdits)> GetUndoStackOrigins()
        {
            return undoStack
                .Select(group =>
                {
                    var aiTurn = group.GetAttribute(AITurnAttrib);
                    return (string.IsNullOrEmpty(aiTurn) ? null : aiTurn,
                        group.GetAttribute(OtherEditsAttrib) == bool.TrueString);
                })
                .ToList();
        }

        /// <summary>
        /// Merges the top <paramref name="count"/> undo steps into one.
        /// </summary>
        internal void MergeTopActionGroups(int count)
        {
            EnsureValidRecorderStates();
            if (coalescingDepth > 0)
                throw new InvalidOperationException("Undo steps cannot be merged while a coalescing scope is open");
            if (count > undoStack.Count)
                throw new ArgumentOutOfRangeException(nameof(count));
            if (count < 2)
                return;

            MergeActionGroupsAbove(undoStack.Count - count);
            undoClient.UpdateUndoRedoStack();
        }

        #endregion

        #region Private Class Helper Methods

        /// <summary>
        /// This method is called at the beginning of any method that requires 
        /// any existing undo group to be closed before proceeding. For example,
        /// UndoRedoRecorder.Undo or UndoRedoRecorder.Redo cannot be called again while there is an
        /// existing undo group that is left open.
        /// </summary>
        private void EnsureValidRecorderStates()
        {
            if (null != currentActionGroup)
            {
                const string message = "An existing open undo group detected";
                throw new InvalidOperationException(message);
            }
        }

        /// <summary>
        /// The recorder calls this method to determine if a given model has 
        /// already been recorded in the active action group. For an example,
        /// if there is a connection between NodeA and NodeB, selecting both 
        /// the nodes and deleting them will cause the connection model to be 
        /// recorded twice (when a node is deleted, its connections are being 
        /// recorded for undo).
        /// </summary>
        /// <param name="group">The action group to check against.</param>
        /// <param name="model">The model to check against.</param>
        /// <returns>Returns true if the model has already been recorded in the
        /// current action group, or false otherwise.</returns>
        private bool IsRecordedInActionGroup(XmlElement group, ModelBase model)
        {
            return null != FindRecordedAction(group, model);
        }

        /// <summary>
        /// Returns the action already recorded for a given model in an action group, or null if
        /// the model has not been recorded in it. See IsRecordedInActionGroup.
        /// </summary>
        private XmlElement FindRecordedAction(XmlElement group, ModelBase model)
        {
            if (null == group)
                throw new ArgumentNullException("group");
            if (null == model)
                throw new ArgumentNullException("model");

            Guid guid = model.GUID;
            foreach (XmlNode childNode in group.ChildNodes)
            {
                // See if the model supports Guid identification, in unit test cases
                // those sample models do not support this so in such cases identity
                // check will not be performed.
                //
                XmlAttribute guidAttribute = childNode.Attributes["guid"];
                if (null != guidAttribute && (guid == Guid.Parse(guidAttribute.Value)))
                    return childNode as XmlElement; // This model was found to be recorded.
            }

            return null;
        }

        private void SetNodeAction(XmlNode childNode, string action)
        {
            XmlAttribute actionAttribute = document.CreateAttribute(UserActionAttrib);
            actionAttribute.Value = action;
            childNode.Attributes.Append(actionAttribute);
        }

        internal XmlElement PopActionGroupFromUndoStack()
        {
            if (CanUndo == false)
            {
                throw new InvalidOperationException("Invalid call to " +
                    "'PopActionGroupFromUndoStack' when the undo stack is empty");
            }

            var actionGroup = undoStack.Pop();

            // A path inside a coalescing scope can pop more groups than it pushed (see
            // CodeBlockEditor.CommitChanges), reaching below the depth the scope opened at.
            // Following the stack down keeps the mark on groups the scope is responsible for.
            if (coalescingDepth > 0 && coalescingStackMark > undoStack.Count)
            {
                coalescingStackMark = undoStack.Count;
            }

            return actionGroup;
        }

        private XmlElement PopActionGroupFromRedoStack()
        {
            if (CanRedo == false)
            {
                throw new InvalidOperationException("Invalid call to " +
                    "'PopActionGroupFromRedoStack' when the undo stack is empty");
            }

            return redoStack.Pop();
        }

        private XmlElement RecordActionInternal(XmlElement group, ModelBase model, UserAction action)
        {
            if (IsRecordedInActionGroup(group, model))
                return null;

            // Serialize the affected model into xml representation
            // and store it under the current action group.
            XmlNode childNode = model.Serialize(document, SaveContext.Undo);
            SetNodeAction(childNode, action.ToString());
            group.AppendChild(childNode);
            return childNode as XmlElement;
        }

        private void NotifyActionRecorded(ModelBase model, UserAction action, XmlElement recorded)
        {
            if (recorded != null)
            {
                ActionRecorded?.Invoke(model, action, recorded);
            }
        }

        private void TagWithAITurn(XmlElement group)
        {
            var aiTurn = CurrentAITurn?.Invoke();
            if (string.IsNullOrEmpty(aiTurn))
                group.SetAttribute(OtherEditsAttrib, bool.TrueString);
            else
                group.SetAttribute(AITurnAttrib, aiTurn);
        }

        private static void CopyAITurnTags(XmlElement from, XmlElement to)
        {
            foreach (var attribute in new[] { AITurnAttrib, OtherEditsAttrib }.Where(from.HasAttribute))
            {
                to.SetAttribute(attribute, from.GetAttribute(attribute));
            }
        }

        private void UndoActionGroup(XmlElement actionGroup)
        {
            // This is the action group where all the undone actions are added.
            XmlElement newGroup = document.CreateElement(ActionGroup);

            // As we iterate through each child node under "actionGroup", 
            // occasionally we may want to append that child node under 
            // "newGroup". This action causes the child node to be removed, and 
            // "actionGroup.ChildNodes" to drop by one. This means that 
            // "actionGroup.ChildNodes" to be non-constant, something the loop 
            // cannot iterate over correctly. So here we make a duplicated copy
            // instead.
            // 
            var actions = actionGroup.ChildNodes.Cast<XmlNode>().ToList();

            using ((undoClient as WorkspaceModel)?.BeginDelayedGraphExecution())
            // In undo scenario, user actions are undone in the reversed order 
            // that they were done (due to inter-dependencies among components).
            // 
            for (int index = actions.Count - 1; index >= 0; index--)
            {
                var element = actions[index] as XmlElement;

                XmlAttribute actionAttribute = element.Attributes[UserActionAttrib];
                var modelActionType = (UserAction)Enum.Parse(typeof(UserAction), actionAttribute.Value);

                switch (modelActionType)
                {
                    // Before undo takes place (to delete the model), the most 
                    // up-to-date model is retrieved and serialized into the 
                    // redo action group so that it can properly be redone later.
                    case UserAction.Creation:

                        ModelBase toBeDeleted = undoClient.GetModelForElement(element);
                        if (toBeDeleted != null)
                        {
                            // A group merged by a coalescing scope can hold a later
                            // modification of the model it creates. Walking in reverse, that
                            // modification has already put the model in the redo group, holding
                            // its latest state, and RecordActionInternal would skip it. Redo
                            // must recreate the model from that state rather than modify a model
                            // that no longer exists, so that entry becomes the creation. It also
                            // moves to where the creation would have been recorded: redo replays
                            // in reverse, and anything recorded between the creation and the
                            // modification -- a connector on this node, say -- must find the
                            // model already recreated.
                            var recorded = FindRecordedAction(newGroup, toBeDeleted);
                            if (recorded == null)
                            {
                                RecordActionInternal(newGroup, toBeDeleted, modelActionType);
                            }
                            else if (recorded.GetAttribute(UserActionAttrib) == UserAction.Modification.ToString())
                            {
                                recorded.SetAttribute(UserActionAttrib, UserAction.Creation.ToString());
                                newGroup.AppendChild(recorded); // Moves it to the end.
                            }

                            undoClient.DeleteModel(element);
                        }
                        break;

                    case UserAction.Modification:
                        ModelBase toBeUpdated = undoClient.GetModelForElement(element);
                        if (toBeUpdated != null)
                        {
                            RecordActionInternal(newGroup, toBeUpdated, modelActionType);
                            undoClient.ReloadModel(element);
                        }
                        break;

                    case UserAction.Deletion:
                        newGroup.AppendChild(element);
                        undoClient.CreateModel(element);
                        break;
                }
            }

            if (actionGroup.GetAttribute(AffectsSavedStateAttrib) == bool.TrueString)
                newGroup.SetAttribute(AffectsSavedStateAttrib, bool.TrueString);
            CopyAITurnTags(actionGroup, newGroup);

            CopyAITurnId(actionGroup, newGroup);
            redoStack.Push(newGroup); // Place the states on the redo-stack.
        }

        private void RedoActionGroup(XmlElement actionGroup)
        {
            // This is the action group where all the redone actions are added.
            XmlElement newGroup = document.CreateElement(ActionGroup);

            // See "UndoActionGroup" above for details why this duplicate.
            var actions = actionGroup.ChildNodes.Cast<XmlNode>().ToList();

            using ((undoClient as WorkspaceModel)?.BeginDelayedGraphExecution())
            // Redo operation is the reversed of undo operation, naturally.
            for (int index = actions.Count - 1; index >= 0; index--)
            {
                var element = actions[index] as XmlElement;
                XmlAttribute actionAttribute = element.Attributes[UserActionAttrib];
                var modelActionType = (UserAction)Enum.Parse(typeof(UserAction), actionAttribute.Value);
                switch (modelActionType)
                {
                    case UserAction.Creation:
                        newGroup.AppendChild(element);
                        undoClient.CreateModel(element);
                        break;

                    case UserAction.Modification:
                        ModelBase toBeUpdated = undoClient.GetModelForElement(element);
                        if (toBeUpdated != null)
                        {

                            RecordActionInternal(newGroup, toBeUpdated, modelActionType);
                            undoClient.ReloadModel(element);
                        }
                        break;

                    case UserAction.Deletion:
                        ModelBase toBeDeleted = undoClient.GetModelForElement(element);
                        if (toBeDeleted != null)
                        {
                            RecordActionInternal(newGroup, toBeDeleted, modelActionType);
                            undoClient.DeleteModel(element);
                        }
                        break;
                }
            }

            if (actionGroup.GetAttribute(AffectsSavedStateAttrib) == bool.TrueString)
                newGroup.SetAttribute(AffectsSavedStateAttrib, bool.TrueString);
            CopyAITurnTags(actionGroup, newGroup);

            CopyAITurnId(actionGroup, newGroup);
            undoStack.Push(newGroup);
        }

        /// <summary>
        /// Keeps a group's AI Assistant turn (see <see cref="TagCoalescingScopeWithAITurn"/>) as it
        /// moves between the undo and redo stacks.
        /// </summary>
        private static void CopyAITurnId(XmlElement from, XmlElement to)
        {
            var turnId = from.GetAttribute(AITurnIdAttrib);
            if (!string.IsNullOrEmpty(turnId))
                to.SetAttribute(AITurnIdAttrib, turnId);
        }

        #endregion

        #region Nested Undo Helper Classes

        private sealed class ActionGroupDisposable : IDisposable
        {
            private readonly UndoRedoRecorder recorder;
            private readonly bool isRoot;

            public ActionGroupDisposable(UndoRedoRecorder recorder, bool isRoot)
            {
                this.recorder = recorder;
                this.isRoot = isRoot;
            }

            public void Dispose()
            {
                if (isRoot)
                {
                    recorder.EndActionGroup();
                }
            }
        }

        private sealed class CoalescingScopeDisposable : IDisposable
        {
            private readonly UndoRedoRecorder recorder;

            // EndCoalescingScope throws when no scope is open, so a second Dispose() would throw
            // rather than no-op. A `using` block never disposes twice, but this object is meant to
            // be held across several separate calls (WorkspaceModel.BeginUndoActionGroup), which
            // can reach a second dispose on an error or teardown path; and a disposable that
            // throws on redispose is a trap, all the more so for one that is public API.
            private bool disposed;

            public CoalescingScopeDisposable(UndoRedoRecorder recorder)
            {
                this.recorder = recorder;
            }

            public void Dispose()
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                recorder.EndCoalescingScope();
            }
        }

        internal class ModelModificationUndoHelper : IDisposable
        {
            private readonly List<ModelBase> models;
            private readonly UndoRedoRecorder recorder;
            private readonly Dictionary<Guid, XmlElement> existingConnectors;
            private readonly Dictionary<Guid, XmlElement> existingPins;
            private readonly Dictionary<Guid, ConnectorModel> remainingConnectors;

            public ModelModificationUndoHelper(UndoRedoRecorder recorder, ModelBase model)
                : this(recorder, new [] { model })
            {
            }

            public ModelModificationUndoHelper(UndoRedoRecorder recorder, IEnumerable<ModelBase> models)
            {
                this.recorder = recorder;

                this.models = new List<ModelBase>(models);
                existingConnectors = new Dictionary<Guid, XmlElement>();
                existingPins = new Dictionary<Guid, XmlElement>();
                remainingConnectors = new Dictionary<Guid, ConnectorModel>();

                var allConnectors = new List<ConnectorModel>();
                using (this.recorder.BeginActionGroup())
                {
                    // Assuming no connectors will be modified as part of this, we 
                    // record the node prior to it being modified. If for some 
                    // reason connectors are dropped/created along the way, then 
                    // this particular action group will be pop off the undo stack.
                    // 
                    foreach (var model in this.models)
                    {
                        var nodeModel = model as NodeModel;
                        if (nodeModel != null)
                            allConnectors.AddRange(nodeModel.AllConnectors);

                        this.recorder.RecordModificationForUndo(model);
                    }
                }

                // Record the existing connectors...
                foreach (var connectorModel in allConnectors)
                {
                    var element = connectorModel.Serialize(
                        recorder.document, SaveContext.Undo);

                    existingConnectors[connectorModel.GUID] = element;

                    foreach(var connectorPin in connectorModel.ConnectorPinModels)
                    {
                        var pinElement = connectorPin.Serialize(
                        recorder.document, SaveContext.Undo);

                        existingPins[connectorPin.GUID] = pinElement;
                    }
                }
            }

            public void Dispose()
            {
                foreach (var modelBase in models)
                {
                    if (!(modelBase is NodeModel)) // Only nodes have connectors.
                        continue;

                    var nodeModel = modelBase as NodeModel;
                    foreach (var connectorModel in nodeModel.AllConnectors)
                    {
                        // Connectors after node is modified.
                        remainingConnectors[connectorModel.GUID] = connectorModel;
                    }
                }

                var removed = new List<XmlElement>();
                var added = new List<ConnectorModel>();
                if (!ComputeDifference(removed, added))
                    return; // No difference in connectors.

                // If there are differences in connector count, some connectors must 
                // have been dropped or created. In this case the originally recorded
                // entry on the undo stack must be discarded, and recreated in the 
                // same action group as these connectors.
                // 
                var previousGroup = recorder.PopFromUndoGroup();

                // Create a new action group to record changes 
                // affecting the node and its connectors.
                using (recorder.BeginActionGroup())
                {
                    // For each of the deleted connectors, record its respective
                    // XmlElement that was serialized before they were deleted.
                    var deletionString = UserAction.Deletion.ToString();
                    foreach (var connector in removed)
                    {
                        recorder.SetNodeAction(connector, deletionString);
                        recorder.currentActionGroup.AppendChild(connector);
                        recorder.NotifyActionRecorded(null, UserAction.Deletion, connector);
                    }

                    foreach (XmlNode childNode in previousGroup.ChildNodes)
                    {
                        // Record the model modification itself.
                        recorder.currentActionGroup.AppendChild(childNode);
                    }

                    foreach (var connector in added)
                    {
                        recorder.RecordCreationForUndo(connector);
                    }

                    // When a new action group is recorded for undo,
                    // the redo stack should always be cleared.
                    if (recorder.redoStack.Count > 0)
                    {
                        throw new InvalidOperationException(
                            "Redo stack should be empty after recording!");
                    }
                }
            }

            private bool ComputeDifference(List<XmlElement> removed, List<ConnectorModel> added)
            {
                // Whatever that was in the existing set but no longer exist...
                var deletedKeys = existingConnectors.Keys.Except(remainingConnectors.Keys);
                removed.AddRange(deletedKeys.Select(key => existingConnectors[key]));

                // Whatever that did not originally exist but got created...
                var addedConnectors = remainingConnectors.Keys.Except(
                    existingConnectors.Keys);

                added.AddRange(addedConnectors.Select(
                    connectorKey => remainingConnectors[connectorKey]));

                return removed.Any() || added.Any();
            }
        }

        #endregion
    }
}
