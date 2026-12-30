using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using ProtoCore;
using ProtoCore.AssociativeGraph;
using ProtoCore.AST.AssociativeAST;
using ProtoCore.DSASM;
using ProtoCore.Mirror;
using ProtoCore.Utils;
using ProtoFFI;
using Dynamo.Utilities;
using System.IO;

namespace ProtoScript.Runners
{
    /// <summary>
    /// A subtree represents a node in graph. It contains a list of AST node.
    /// </summary>
    public struct Subtree
    {
        /// <summary>
        /// The GUID of corresponding UI node.
        /// </summary>
        public Guid GUID;

        /// <summary>
        /// Specify if all ast nodes should be executed.
        /// </summary>
        public bool ForceExecution;

        /// <summary>
        /// Sepcify if the VM should do delta computation for these ASTs
        /// By default it is true.
        /// </summary>
        public bool DeltaComputation;

        public List<AssociativeNode> AstNodes;
        public List<AssociativeNode> ModifiedAstNodes;
        internal bool IsInput;

        public Subtree(List<AssociativeNode> astNodes, System.Guid guid)
        {
            GUID = guid;
            AstNodes = astNodes;
            ForceExecution = false;
            DeltaComputation = true;
            ModifiedAstNodes = new List<AssociativeNode>();
            IsInput = false;
        }

        public Subtree(Subtree other)
        {
            GUID = other.GUID;
            AstNodes = other.AstNodes;
            ForceExecution = other.ForceExecution;
            DeltaComputation = other.DeltaComputation;
            ModifiedAstNodes = other.ModifiedAstNodes;
            IsInput = other.IsInput;
        }

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(GUID.ToString() + " " + ForceExecution + " ");
            if (AstNodes != null)
                AstNodes.ForEach((a) => sb.AppendLine(a.ToString()));
            else
                sb.AppendLine("AstNodes: null");
            return sb.ToString();

        }
    }

    /// <summary>
    /// GraphSyncData contains three lists: Subtrees that are added, modified
    /// and deleted in a session.
    /// </summary>
    public class GraphSyncData
    {
        /// <summary>
        /// Session ID
        /// </summary>
        public Guid SessionID
        {
            get;
            private set;
        }

        /// <summary>
        /// Deleted sub trees.
        /// </summary>
        public List<Subtree> DeletedSubtrees
        {
            get;
            private set;
        }

        /// <summary>
        /// Added sub trees.
        /// </summary>
        public List<Subtree> AddedSubtrees
        {
            get;
            private set;
        }

        /// <summary>
        /// Modified sub trees.
        /// </summary>
        public List<Subtree> ModifiedSubtrees
        {
            get;
            private set;
        }

        /// <summary>
        /// Newly added nodes' IDs.
        /// </summary>
        public IEnumerable<Guid> AddedNodeIDs
        {
            get
            {
                return AddedSubtrees.Select(ts => ts.GUID);
            }
        }

        /// <summary>
        /// Modified nodes' IDs.
        /// </summary>
        public IEnumerable<Guid> ModifiedNodeIDs
        {
            get
            {
                return ModifiedSubtrees.Select(ts => ts.GUID);
            }
        }

        /// <summary>
        /// Deleted nodes' IDs.
        /// </summary>
        public IEnumerable<Guid> DeletedNodeIDs 
        {
            get
            {
                return DeletedSubtrees.Select(ts => ts.GUID);
            }
        }

        /// <summary>
        /// All node IDs in this graph sync data.
        /// </summary>
        public IEnumerable<Guid> NodeIDs
        {
            get
            {
                return AddedNodeIDs.Concat(ModifiedNodeIDs).Concat(DeletedNodeIDs);
            }
        }

        public GraphSyncData(List<Subtree> deleted, List<Subtree> added, List<Subtree> modified):
            this(Guid.Empty, deleted, added, modified)
        {
        }

        public GraphSyncData(Guid sessionID, List<Subtree> deleted, List<Subtree> added, List<Subtree> modified)
        {
            SessionID = sessionID;
            DeletedSubtrees = deleted ?? new List<Subtree>();
            AddedSubtrees = added ?? new List<Subtree>();
            ModifiedSubtrees = modified ?? new List<Subtree>();
        }

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("SyncData");
            sb.AppendLine("Deleted Subtrees: " + DeletedSubtrees.Count);
            DeletedSubtrees.ForEach((t) => sb.AppendLine("\t" + t.ToString()));

            sb.AppendLine("Added Subtrees: " + AddedSubtrees.Count);
            AddedSubtrees.ForEach((t) => sb.AppendLine("\t" + t.ToString()));

            sb.AppendLine("Modified Subtrees: " + ModifiedSubtrees.Count);
            ModifiedSubtrees.ForEach((t) => sb.AppendLine("\t" + t.ToString()));

            return sb.ToString();
        }
    }

    /// <summary>
    /// This is the data returned by ChangeSetComputer and consumed by ChangeSetApplier
    /// </summary>
    public class ChangeSetData
    {
        public ChangeSetData() { }
        public bool ContainsDeltaAST = false;
        public List<AssociativeNode> DeletedBinaryExprASTNodes;
        public List<AssociativeNode> DeletedFunctionDefASTNodes;
        public List<AssociativeNode> RemovedBinaryNodesFromModification;
        public List<AssociativeNode> ModifiedNodesForRuntimeSetValue;
        public List<AssociativeNode> RemovedFunctionDefNodesFromModification;
        public List<AssociativeNode> ForceExecuteASTList;
        public List<AssociativeNode> ModifiedFunctions;
        public List<AssociativeNode> ModifiedNestedLangBlock;
    }

    /// <summary>
    /// ChangeSetApplier modifes the VM state given the changes computed from a ChangeSetComputer instance
    /// </summary>
    public class ChangeSetApplier
    {
        private ProtoCore.Core core = null;
        private RuntimeCore runtimeCore = null;

        public void Apply(ProtoCore.Core core, RuntimeCore runtimeCore, ChangeSetData changeSet)
        {
            Validity.Assert(null != changeSet);
            this.core = core;
            this.runtimeCore = runtimeCore;
            ApplyChangeSetDeleted(changeSet);
            ApplyChangeSetModified(changeSet);
            ApplyChangeSetForceExecute(changeSet);
        }

        private void ApplyChangeSetDeleted(ChangeSetData changeSet)
        {
            DeactivateGraphnodes(changeSet.DeletedBinaryExprASTNodes);
            ReActivateGraphNodesInCycle(changeSet.DeletedBinaryExprASTNodes);
            RemoveValuesForDeletedNodes(changeSet.DeletedBinaryExprASTNodes);
            UndefineFunctions(changeSet.DeletedFunctionDefASTNodes);
            ProtoCore.AssociativeEngine.Utils.MarkGraphNodesDirtyFromFunctionRedef(runtimeCore, changeSet.DeletedFunctionDefASTNodes);
        }

        private void ApplyChangeSetModified(ChangeSetData changeSet)
        {
            ClearModifiedNestedBlocks(changeSet.ModifiedNestedLangBlock);

            DeactivateGraphnodes(changeSet.RemovedBinaryNodesFromModification);

            ReActivateGraphNodesInCycle(changeSet.RemovedBinaryNodesFromModification);

            // Set new value for modified ASTs
            SetValueForModifiedNodes(changeSet.ModifiedNodesForRuntimeSetValue);

            // Undefine a function that was removed 
            UndefineFunctions(changeSet.RemovedFunctionDefNodesFromModification);

            // Mark all graphnodes dependent on the removed function as dirty
            ProtoCore.AssociativeEngine.Utils.MarkGraphNodesDirtyFromFunctionRedef(runtimeCore, changeSet.RemovedFunctionDefNodesFromModification);

            // Mark all graphnodes dependent on the modified functions as dirty
            ProtoCore.AssociativeEngine.Utils.MarkGraphNodesDirtyFromFunctionRedef(runtimeCore, changeSet.ModifiedFunctions);
        }


        private void ApplyChangeSetForceExecute(ChangeSetData changeSet)
        {
            // Check if there are nodes to force execute
            if (changeSet.ForceExecuteASTList.Count > 0)
            {
                // Mark all graphnodes dirty which are associated with the force exec ASTs
                var firstDirtyNode = ProtoCore.AssociativeEngine.Utils.MarkGraphNodesDirtyAtGlobalScope(
                    runtimeCore, changeSet.ForceExecuteASTList);

                // MarkGraphNodesDirtyAtGlobalScope only matches graph nodes that are still active,
                // and ApplyChangeSetModified has already run by this point, so every force-executed
                // AST whose graph nodes it deactivated has nothing left to mark dirty. This used to
                // fail a bare assert and reach the user as an engine failure dialog with no message
                // at all (DYN-10740). It is not a fatal condition: whatever replaced the deactivated
                // graph nodes is compiled later in this same sync and will execute, so the request
                // to re-execute is already satisfied. Leave the entrypoint to the code generator.
                if (firstDirtyNode == null)
                {
                    return;
                }

                // If the only ASTs to execute are force exec, then set the entrypoint here.
                // Otherwise the entrypoint is set by the code generator when the new ASTs are compiled
                if (!changeSet.ContainsDeltaAST)
                {
                    runtimeCore.SetStartPC(firstDirtyNode.updateBlock.startpc);
                }
            }
        }

        private void ReActivateGraphNodesInCycle(List<AssociativeNode> nodeList)
        {
            if (nodeList == null || !nodeList.Any()) return;

            var assocGraph = core.DSExecutable.instrStreamList[0].dependencyGraph;
            var graphNodes = assocGraph.GetGraphNodesAtScope(Constants.kInvalidIndex, Constants.kInvalidIndex);

            foreach (var node in nodeList)
            {
                var bNode = node as BinaryExpressionNode;

                var identifier = bNode?.LeftNode as IdentifierNode;
                if (identifier == null) continue;

                var rootNodes = new List<GraphNode>();
                foreach(var gNode in graphNodes)
                {
                    if(identifier.Value == gNode.updateNodeRefList[0].nodeList[0].symbol.name)
                    {
                        rootNodes.Add(gNode);
                    }
                }

                foreach (var rootNode in rootNodes)
                {
                    // Walk the dependency graph for the rootNode and clear cycles from dependent graph nodes.
                    var guids = rootNode.ClearCycles(graphNodes);

                    // Clear warnings for all graphnodes participating in cycle.
                    foreach (var id in guids)
                    {
                        core.BuildStatus.ClearWarningsForGraph(id);
                    }
                }
            }
        }

        /// <summary>
        /// Get the StackValue to be set at runtime
        /// The StackValue can be a primitive or an object
        /// Currently, only primitives are supported
        /// </summary>
        /// <param name="bnode"></param>
        /// <returns></returns>
        private StackValue GetStackValueForRuntime(BinaryExpressionNode bnode)
        {
            StackValue svSet = StackValue.BuildNull();
            if (CoreUtils.IsPrimitiveASTNode(bnode.RightNode))
            {
                svSet = CoreUtils.BuildStackValueForPrimitive(bnode.RightNode, this.runtimeCore);
            }
            else
            {
                // Build or retrieve a DS Pointer (object) and set it here
                // DS Pointer must be created and set on the DS heap)
                svSet = StackValue.BuildNull();
            }
            return svSet;
        }

        /// <summary>
        /// Sets a new rhs for binary asts that were modified
        /// Sets the VM entry point
        /// </summary>
        /// <param name="modifiedNodes"></param>
        private void SetValueForModifiedNodes(List<AssociativeNode> modifiedNodes)
        {
            foreach(var node in modifiedNodes)
            {
                var bnode = node as BinaryExpressionNode;
                if (bnode == null) continue;

                StackValue sv = GetStackValueForRuntime(bnode);
                runtimeCore.ExecutionInstance.CurrentDSASMExec.SetAssociativeUpdateRegister(bnode.OriginalAstID, sv);
            }
            GraphNode gnode = ProtoCore.AssociativeEngine.Utils.MarkGraphNodesDirtyAtGlobalScope(runtimeCore, modifiedNodes);
            if (gnode == null) return;

            var startPC = gnode.updateBlock.startpc;
            Validity.Assert(startPC != Constants.kInvalidIndex);
            runtimeCore.SetStartPC(startPC);
        }

        private void RemoveValuesForDeletedNodes(List<AssociativeNode> deletedNodes)
        {
            var bNodes = deletedNodes.OfType<BinaryExpressionNode>();
            foreach (var node in bNodes)
            {
                runtimeCore.ExecutionInstance.CurrentDSASMExec.DeleteUpdateRegister(node.OriginalAstID);
            }
        }

        /// <summary>
        /// Deactivate a single graphnode regardless of its associated dependencies
        /// </summary>
        /// <param name="nodeList"></param>
        private void DeactivateGraphnodes(List<AssociativeNode> nodeList)
        {
            if (null == nodeList)
            {
                return;
            }

            var workingStack = new Stack<AssociativeNode>(nodeList);
            var astIDs = new HashSet<int>();

            while (workingStack.Any())
            {
                var node = workingStack.Pop() as BinaryExpressionNode;
                if (node != null)
                {
                    astIDs.Add(node.OriginalAstID);
                    workingStack.Push(node.RightNode);
                }
            }

            if (!astIDs.Any())
            {
                return;
            }

            foreach (var gnode in core.DSExecutable.instrStreamList[0].dependencyGraph.GraphList)
            {
                if (astIDs.Contains(gnode.OriginalAstID))
                {
                    gnode.isActive = false;
                }
            }
        }


        /// <summary>
        /// This method updates a redefined function
        /// </summary>
        /// <param name="subtree"></param>
        /// <returns></returns>
        private void UndefineFunctions(IEnumerable<AssociativeNode> functionDefintions)
        {
            foreach (var funcDef in functionDefintions)
            {
                core.SetFunctionInactive(funcDef as FunctionDefinitionNode);
            }
        }

        /// <summary>
        /// Removes the modified nested block from the VM codegens in preparation for the next run
        /// </summary>
        /// <param name="modifuedGuids"></param>
        private void ClearModifiedNestedBlocks(List<AssociativeNode> astNodes)
        {
            BinaryExpressionNode bnode = null;
            foreach (AssociativeNode node in astNodes)
            {
                bnode = node as BinaryExpressionNode;
                if (bnode.RightNode is LanguageBlockNode)
                {
                    if (core.CodeBlockList[0].children != null)
                    {
                        core.CodeBlockList[0].children.RemoveAll(x => x.guid == bnode.guid);
                    }

                    // Remove from the global codeblocks
                    core.CodeBlockList.RemoveAll(x => x.guid == bnode.guid);// && x.AstID == bnode.OriginalAstID);

                    // Remove from the runtime codeblocks
                    var keysToRemove = core.CompleteCodeBlockDict.Where(x => x.Value.guid == bnode.guid).Select(x => x.Key).ToList();
                    keysToRemove.ForEach(key => core.CompleteCodeBlockDict.Remove(key));
                }
            }
        }
    }

    /// <summary>
    /// ChangeSetComputer handles delta computation of AST's
    /// </summary>
    public class ChangeSetComputer
    {
        private Dictionary<System.Guid, Subtree> currentSubTreeList = null;
        private ProtoCore.Core core = null;
        private ProtoCore.RuntimeCore runtimeCore = null;

        public ChangeSetData csData { get; private set; }

        public ChangeSetComputer(ProtoCore.Core core, ProtoCore.RuntimeCore runtimeCore)
        {
            this.core = core;
            this.runtimeCore = runtimeCore;
            currentSubTreeList = new Dictionary<Guid, Subtree>();
        }

        /// <summary>
        /// Deep clone the change set computer
        /// </summary>
        /// <param name="other"></param>
        /// <returns></returns>
        public ChangeSetComputer Clone()
        {
            ChangeSetComputer comp = new ChangeSetComputer(this.core, this.runtimeCore);

            comp.currentSubTreeList = new Dictionary<Guid, Subtree>();
            foreach (var subTreePairs in currentSubTreeList)
            {
                comp.currentSubTreeList.Add(subTreePairs.Key, subTreePairs.Value); 
            }
            
            if (csData != null)
            {
                comp.csData = new ChangeSetData();
                comp.csData.ContainsDeltaAST = csData.ContainsDeltaAST;
                comp.csData.DeletedBinaryExprASTNodes = new List<AssociativeNode>(csData.DeletedBinaryExprASTNodes);
                comp.csData.DeletedFunctionDefASTNodes = new List<AssociativeNode>(csData.DeletedFunctionDefASTNodes);
                comp.csData.RemovedBinaryNodesFromModification = new List<AssociativeNode>(csData.RemovedBinaryNodesFromModification);
                comp.csData.ModifiedNodesForRuntimeSetValue = new List<AssociativeNode>(csData.ModifiedNodesForRuntimeSetValue);
                comp.csData.RemovedFunctionDefNodesFromModification = new List<AssociativeNode>(csData.RemovedFunctionDefNodesFromModification);
                comp.csData.ForceExecuteASTList = new List<AssociativeNode>(csData.ForceExecuteASTList);
                comp.csData.ModifiedFunctions = new List<AssociativeNode>(csData.ModifiedFunctions);
                comp.csData.ModifiedNestedLangBlock = new List<AssociativeNode>(csData.ModifiedNestedLangBlock);
            }
            return comp;
        }

        /// <summary>
        /// Given deltaGraphNodes, estimate the reachable graphnodes from the live core
        /// </summary>
        /// <param name="liveCore"></param>
        /// <param name="deltaGraphNodes"></param>
        /// <returns></returns>
        private List<GraphNode> EstimateReachableGraphNodes(RuntimeCore rt, List<GraphNode> deltaGraphNodes)
        {
            List<GraphNode> reachableNodes = new List<GraphNode>();
            foreach (GraphNode executingNode in deltaGraphNodes)
            {
                reachableNodes.AddRange(ProtoCore.AssociativeEngine.Utils.UpdateDependencyGraph(
                    executingNode,
                    rt.CurrentExecutive.CurrentDSASMExec,
                    executingNode.exprUID,
                    executingNode.IsSSANode(),
                    true,
                    0,
                    true));
            }
            return reachableNodes;
        }

        /// <summary>
        /// Estimate the nodes that are affected by the changes in astList
        /// Returns a list of guids that map to the affected nodes
        /// </summary>
        /// <param name="astList"></param>
        /// <returns></returns>
        public List<Guid> EstimateNodesAffectedByASTList(List<AssociativeNode> astList)
        {
            List<Guid> cbnGuidList = new List<Guid>();

            // Get the VM graphnodes associated with the astList
            List<GraphNode> deltaGraphNodeList = ProtoCore.AssociativeEngine.Utils.GetGraphNodesFromAST(core.DSExecutable, astList);
            
            // Get the reachable VM graphnodes  given the modified graphnode list
            List<GraphNode> reachableNodes = EstimateReachableGraphNodes(runtimeCore, deltaGraphNodeList);

            // Append the modified nodes(deltaGraphNodeList) into the reachable list as they are also going to be executed when run
            reachableNodes.AddRange(deltaGraphNodeList);

            // Get the list of guid's of the ASTs
            foreach (GraphNode graphnode in reachableNodes)
            {
                if (!cbnGuidList.Contains(graphnode.guid))
                {
                    cbnGuidList.Add(graphnode.guid);
                }
            }
            return cbnGuidList;
        }

        private IEnumerable<AssociativeNode> GetDeltaAstListDeleted(IEnumerable<Subtree> deletedSubTrees)
        {
            var deltaAstList = new List<AssociativeNode>();
            csData.DeletedBinaryExprASTNodes = new List<AssociativeNode>();
            csData.DeletedFunctionDefASTNodes = new List<AssociativeNode>();

            if (deletedSubTrees == null || !deletedSubTrees.Any())
            {
                return deltaAstList;
            }

            foreach (var st in deletedSubTrees)
            {
                var deletedBinaryExpressions = new List<AssociativeNode>();

                if (st.AstNodes != null && st.AstNodes.Any())
                {
                    deletedBinaryExpressions.AddRange(st.AstNodes);
                }
                else
                {
                    // Handle the case where only the GUID of the deleted subtree was provided
                    // Get the cached subtree that is now being deleted
                    Subtree removeSubTree;
                    if (currentSubTreeList.TryGetValue(st.GUID, out removeSubTree))
                    {
                        if (removeSubTree.AstNodes != null)
                        {
                            deletedBinaryExpressions.AddRange(removeSubTree.AstNodes);
                        }
                    }
                }

                // Cache removed function definitions
                Subtree oldSubTree;
                if (currentSubTreeList.TryGetValue(st.GUID, out oldSubTree))
                {
                    if (oldSubTree.AstNodes != null)
                    {
                        csData.DeletedFunctionDefASTNodes.AddRange(oldSubTree.AstNodes.Where(n => n is FunctionDefinitionNode));
                    }
                    currentSubTreeList.Remove(st.GUID);
                }

                // Build the nullify ASTs
                var nullNodes = BuildNullAssignments(deletedBinaryExpressions, st.GUID);
                deltaAstList.AddRange(nullNodes);

                core.BuildStatus.ClearWarningsForGraph(st.GUID);
                runtimeCore.RuntimeStatus.ClearWarningsForGraph(st.GUID);
                csData.DeletedBinaryExprASTNodes.AddRange(deletedBinaryExpressions);
            }

            return deltaAstList;
        }

        internal IEnumerable<AssociativeNode> GetDeltaAstListAdded(IEnumerable<Subtree> addedSubTrees)
        {
            var deltaAstList = new List<AssociativeNode>();            
            if (addedSubTrees != null)
            {
                foreach (var st in addedSubTrees)
                {
                    currentSubTreeList.Add(st.GUID, st);

                    if (st.AstNodes != null)
                    {
                        deltaAstList.AddRange(st.AstNodes);

                        foreach (AssociativeNode node in st.AstNodes)
                        {
                            var bnode = node as BinaryExpressionNode;
                            if (bnode != null)
                            {
                                bnode.guid = st.GUID;
                                bnode.IsInputExpression = st.IsInput;
                            }

                            SetNestedLanguageBlockASTGuids(st.GUID, new List<ProtoCore.AST.Node>() { bnode });
                        }
                    }
                }
            }

            return deltaAstList;
        }

        /// <summary>
        /// Traverse the list of ASTs and set the guid of the nested binary expressions
        /// </summary>
        /// <param name="guid"></param>
        /// <param name="astList"></param>
        private void SetNestedLanguageBlockASTGuids(Guid guid, List<ProtoCore.AST.Node> astList)
        {
            foreach (ProtoCore.AST.Node node in astList)
            {
                ProtoCore.AST.Node rightNode = null;
                if (node is ProtoCore.AST.AssociativeAST.BinaryExpressionNode)
                {
                    (node as ProtoCore.AST.AssociativeAST.BinaryExpressionNode).guid = guid;
                    rightNode = (node as ProtoCore.AST.AssociativeAST.BinaryExpressionNode).RightNode;
                }
                else if (node is ProtoCore.AST.ImperativeAST.BinaryExpressionNode)
                {
                    (node as ProtoCore.AST.ImperativeAST.BinaryExpressionNode).guid = guid;
                    rightNode = (node as ProtoCore.AST.ImperativeAST.BinaryExpressionNode).RightNode;
                }

                ProtoCore.AST.Node langblock = null;
                List<ProtoCore.AST.Node> nextAstList = new List<ProtoCore.AST.Node>();
                if (rightNode is ProtoCore.AST.AssociativeAST.LanguageBlockNode)
                {
                    langblock = (rightNode as ProtoCore.AST.AssociativeAST.LanguageBlockNode).CodeBlockNode;
                }
                else if (rightNode is ProtoCore.AST.ImperativeAST.LanguageBlockNode)
                {
                    langblock = (rightNode as ProtoCore.AST.ImperativeAST.LanguageBlockNode).CodeBlockNode;
                }

                if (langblock != null)
                {
                    if (langblock is ProtoCore.AST.AssociativeAST.CodeBlockNode)
                    {
                        ProtoCore.AST.AssociativeAST.CodeBlockNode codeBlock = langblock as ProtoCore.AST.AssociativeAST.CodeBlockNode;
                        foreach (ProtoCore.AST.AssociativeAST.AssociativeNode assocNode in codeBlock.Body)
                        {
                            nextAstList.Add(assocNode as ProtoCore.AST.Node);
                        }
                    }
                    else if (langblock is ProtoCore.AST.ImperativeAST.CodeBlockNode)
                    {
                        ProtoCore.AST.ImperativeAST.CodeBlockNode codeBlock = langblock as ProtoCore.AST.ImperativeAST.CodeBlockNode;
                        foreach (ProtoCore.AST.ImperativeAST.ImperativeNode imperativeNode in codeBlock.Body)
                        {
                            nextAstList.Add(imperativeNode as ProtoCore.AST.Node);
                        }
                    }
                }
                SetNestedLanguageBlockASTGuids(guid, nextAstList);
            }
        }

        /// <summary>
        /// Compares two AST nodes by textual content rather than object identity.
        /// BuildAst always creates fresh objects, so reference equality fails even for
        /// semantically unchanged nodes. ToString() produces a stable, identity-independent
        /// representation that reflects the actual code the node will generate.
        ///
        /// ToString() alone is not always sufficient: FunctionCallNode.ToString() returns the
        /// literal "null" for internal methods (those starting with '%') whose unprefixed name
        /// doesn't parse as a binary or unary operator (e.g. "%conditionalIf" used by the If
        /// node), hiding the actual arguments and their replication guides. When the stringified
        /// form contains "null" — the narrow case where the textual form may be lossy — fall
        /// back to the structural Equals operator (overridden on each AssociativeNode subclass
        /// to do recursive content comparison) to confirm the match. ASTs that don't stringify
        /// to a form containing "null" use only the fast textual comparison.
        /// </summary>
        private static bool AreAstNodesContentEqual(AssociativeNode a, AssociativeNode b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            var sa = a.ToString();
            var sb = b.ToString();
            if (sa != sb) return false;
            if (sa.Contains(ProtoCore.DSDefinitions.Keyword.Null))
            {
                return a.Equals(b);
            }
            return true;
        }

        /// <summary>
        /// Returns true if the subtree's AST nodes differ from the cached version.
        /// Used to distinguish structural changes (reconnect) from identity changes (slider value).
        /// Detects both additions (new nodes not in cache) and removals (cached nodes no longer present).
        /// Uses content-based comparison so that freshly compiled but semantically unchanged nodes
        /// are correctly detected as unmodified.
        /// </summary>
        private bool SubtreeHasActualChanges(Subtree subtree)
        {
            Subtree cached;
            if (!currentSubTreeList.TryGetValue(subtree.GUID, out cached) || cached.AstNodes == null)
                return subtree.AstNodes != null && subtree.AstNodes.Any();

            var newNodes = subtree.AstNodes;
            var cachedNodes = cached.AstNodes;

            // Null or empty new AST when cache had content means all nodes were removed.
            if (newNodes == null || !newNodes.Any())
                return cachedNodes.Any();

            // Different count means nodes were added or removed.
            if (newNodes.Count() != cachedNodes.Count())
                return true;

            // Same count: any new node absent from the cache indicates a structural change.
            // Build a lookup of cached nodes by their textual form (each stringified once) so the
            // scan below is O(n+m) rather than a nested O(n*m) re-stringification. Buckets keep the
            // actual nodes so the lossy "null" case can confirm via the structural Equals operator,
            // preserving AreAstNodesContentEqual's semantics.
            var cachedByString = new Dictionary<string, List<AssociativeNode>>();
            foreach (var prev in cachedNodes)
            {
                var key = prev.ToString();
                if (!cachedByString.TryGetValue(key, out var bucket))
                    cachedByString[key] = bucket = new List<AssociativeNode>();
                bucket.Add(prev);
            }

            // A new node is "present" if some cached node matches it by content.
            return newNodes.Any(node =>
            {
                var key = node.ToString();
                if (!cachedByString.TryGetValue(key, out var bucket))
                    return true;                                // no textual match -> structural change
                if (!key.Contains(ProtoCore.DSDefinitions.Keyword.Null))
                    return false;                               // textual match is sufficient -> present
                return !bucket.Any(prev => node.Equals(prev));  // lossy form -> confirm structurally
            });
        }

        /// <summary>
        /// Update the cached ASTs in the subtree given the modified ASTs
        /// </summary>
        /// <param name="st"></param>
        /// <param name="modifiedASTList"></param>
        /// <param name="subtreeWasForceRecompiled">
        /// True when the caller has already scheduled this subtree's cached graph nodes for
        /// deactivation and replaced them with freshly compiled clones. Those clones re-execute the
        /// subtree on their own, so its cached ASTs must not also be added to ForceExecuteASTList -
        /// they refer to the graph nodes being deactivated, and marking them dirty is impossible.
        /// </param>
        /// <param name="keepStatementOrder">
        /// True when the subtree was recompiled in statement order. The cache then keeps the subtree's
        /// statement order rather than putting unchanged statements first, so a later recompile that
        /// clones the cache (the force-recompile path in GetDeltaAstListModified) keeps each statement
        /// between its profiling markers (DYN-11168).
        /// </param>
        private void UpdateCachedASTList(Subtree st, List<AssociativeNode> modifiedASTList,
            bool subtreeWasForceRecompiled = false, bool keepStatementOrder = false)
        {
            List<AssociativeNode> removedModifiedNodes = new List<AssociativeNode>();

            // Disable removed nodes from the cache
            Subtree oldSubTree;
            bool cachedTreeExists = currentSubTreeList.TryGetValue(st.GUID, out oldSubTree);

            if (cachedTreeExists && oldSubTree.AstNodes != null)
            {
                List<AssociativeNode> removedNodes = GetInactiveASTList(oldSubTree.AstNodes, st.AstNodes);

                // Removed profiling markers are always deactivated, whichever branch below runs. Input
                // subtrees otherwise keep their removed statements active, but
                // turning profiling off force-executes every node, input nodes included. A marker left
                // active would keep running, pile up each time profiling is turned back on, and could be
                // the last statement a run executes. That last statement prefixes the next run's callsite
                // IDs, so the node would lose its trace data (DYN-11176).
                var removedMarkers = removedNodes.OfType<BinaryExpressionNode>().Where(b => b.IsProfilingMarker).ToList();
                if (removedMarkers.Any())
                {
                    removedNodes = removedNodes.Where(n => !(n is BinaryExpressionNode b && b.IsProfilingMarker)).ToList();
                    csData.RemovedBinaryNodesFromModification.AddRange(removedMarkers);
                }

                // TODO: test this if-logic if necessary for optimized execution
                if (st.IsInput && removedNodes.Any())
                {
                    if (removedNodes.Count == modifiedASTList.Count)
                    {
                        for (int i = 0; i < removedNodes.Count; i++)
                        {
                            if (modifiedASTList[i] is BinaryExpressionNode modifiedNode && removedNodes[i] is BinaryExpressionNode removedNode)
                            {
                                modifiedNode.OriginalAstID = removedNode.OriginalAstID;
                            }
                        }
                    }
                }
                else
                {
                    // Deactivate removed statements, force-executed subtree or not. A statement left
                    // active keeps running next to the one that replaced it (DYN-11208).
                    // We only need the removed binary ASTs
                    // Function definitions are handled in ChangeSetData.RemovedFunctionDefNodesFromModification
                    csData.RemovedBinaryNodesFromModification.AddRange(removedNodes.Where(n => n is BinaryExpressionNode));
                }

                foreach (var removedAST in csData.RemovedBinaryNodesFromModification)
                {
                    core.BuildStatus.ClearWarningsForAst(removedAST.ID);
                    runtimeCore.RuntimeStatus.ClearWarningsForAst(removedAST.ID);
                }
            }

            // Cache the modifed functions
            //var modifiedFunctions = st.AstNodes.Where(n => n is FunctionDefinitionNode);
            var modifiedFunctions = modifiedASTList.Where(n => n is FunctionDefinitionNode);
            csData.ModifiedFunctions.AddRange(modifiedFunctions);

            // Handle cached subtree
            if (!cachedTreeExists)
            {
                // Cache the subtree if it does not exist yet
                // This scenario is possible if a subtree was deleted and the same subtree was added again as a modified subtree
                currentSubTreeList.Add(st.GUID, st);
            }
            else
            {
                if (null == oldSubTree.AstNodes)
                {
                    // The ast list for this subtree is null
                    // This is due to the liverunner being passed an empty astlist, such as a codeblock with no content
                    // Populate this subtree with the current ast contents
                    oldSubTree.AstNodes = modifiedASTList;
                    currentSubTreeList[st.GUID] = oldSubTree;
                }
                else
                {
                    var unmodifiedASTs = GetUnmodifiedASTList(oldSubTree.AstNodes, st.AstNodes);
                    if (st.ForceExecution && !subtreeWasForceRecompiled)
                    {
                        // Get the cached AST and append it to the changeSet
                        csData.ForceExecuteASTList.AddRange(unmodifiedASTs);
                    }

                    // Update the cached AST to reflect the change

                    List<AssociativeNode> newCachedASTList = keepStatementOrder
                        ? GetCachedASTListInStatementOrder(st.AstNodes, unmodifiedASTs, modifiedASTList)
                        : unmodifiedASTs.Concat(modifiedASTList).ToList();

                    // ================================================================================
                    // Get a list of functions that were removed
                    // This is the list of functions that exist in oldSubTree.AstNodes and no longer exist in st.AstNodes
                    // This will passed to the changeset applier to handle removed functions in the VM
                    // ================================================================================
                    IEnumerable<AssociativeNode> removedFunctions = oldSubTree.AstNodes.Where(f => f is FunctionDefinitionNode && !st.AstNodes.Contains(f));
                    csData.RemovedFunctionDefNodesFromModification.AddRange(removedFunctions);

                    st.AstNodes.Clear();
                    st.AstNodes.AddRange(newCachedASTList);
                    currentSubTreeList[st.GUID] = st;
                }
            }
        }

        /// <summary>
        /// Builds a subtree's new cached AST list in the subtree's statement order (DYN-11168).
        /// </summary>
        /// <param name="subtreeAstNodes">The subtree's statements, in order.</param>
        /// <param name="unmodifiedASTs">The cached statements that are unchanged.</param>
        /// <param name="modifiedASTList">The subtree's modified statements.</param>
        /// <returns>
        /// Modified statements as they are and each unchanged statement's cached node, in subtree order.
        /// Anything not matched is appended, so no cached statement is lost.
        /// </returns>
        private List<AssociativeNode> GetCachedASTListInStatementOrder(List<AssociativeNode> subtreeAstNodes,
            List<AssociativeNode> unmodifiedASTs, List<AssociativeNode> modifiedASTList)
        {
            var remainingUnmodified = new List<AssociativeNode>(unmodifiedASTs);
            var remainingModified = new List<AssociativeNode>(modifiedASTList);
            var orderedList = new List<AssociativeNode>();

            foreach (var node in subtreeAstNodes)
            {
                int modifiedIndex = remainingModified.FindIndex(m => ReferenceEquals(m, node));
                if (modifiedIndex >= 0)
                {
                    orderedList.Add(node);
                    remainingModified.RemoveAt(modifiedIndex);
                    continue;
                }

                int unmodifiedIndex = remainingUnmodified.FindIndex(c => AreAstNodesContentEqual(c, node));
                if (unmodifiedIndex >= 0)
                {
                    orderedList.Add(remainingUnmodified[unmodifiedIndex]);
                    remainingUnmodified.RemoveAt(unmodifiedIndex);
                }
            }

            orderedList.AddRange(remainingUnmodified);
            orderedList.AddRange(remainingModified);
            return orderedList;
        }

        /// <summary>
        /// Handles a force-executed subtree that gained new statements ahead of statements it already had.
        /// </summary>
        /// <remarks>
        /// Normally the new statements are compiled at new, higher PCs, while the unchanged ones are
        /// force-executed at their old, lower PCs. The unchanged ones then run before the new ones even
        /// though they come after them in the subtree. Enabling profiling does exactly this: it adds a
        /// begin marker ahead of the node's statement and an end marker after it, so the node ran before
        /// its begin marker and its time was credited to other nodes (DYN-11168).
        ///
        /// In that case this method schedules the unchanged statements' graph nodes for deactivation and
        /// returns the whole subtree to compile in statement order: modified statements as they are, and
        /// clones of the cached unchanged ones. This is the same clone-and-deactivate approach as the
        /// force-recompile path in <see cref="GetDeltaAstListModified"/>.
        ///
        /// Subtrees with modified input statements are left to the normal path. Their new values are set
        /// at runtime (ModifiedNodesForRuntimeSetValue) rather than recompiled, so this method does not
        /// handle them. That only happens when an input node's value changes in the same sync that turns
        /// profiling on; an input node's own execution time is negligible, and nodes fed by input nodes
        /// are not affected.
        /// </remarks>
        /// <param name="subtree">The modified subtree.</param>
        /// <param name="forceExecutionRequested">
        /// Whether force execution was requested for the subtree. Read before <see cref="GetModifiedNodes"/>
        /// runs, so it does not depend on what that method does to the subtree.
        /// </param>
        /// <param name="modifiedASTList">The subtree's modified statements.</param>
        /// <param name="modifiedInputAST">The subtree's modified input statements.</param>
        /// <returns>
        /// The statements to compile, in subtree order, or null when the subtree needs no reordering.
        /// </returns>
        private List<AssociativeNode> GetForceExecutedSubtreeInStatementOrder(Subtree subtree,
            bool forceExecutionRequested, List<AssociativeNode> modifiedASTList,
            List<AssociativeNode> modifiedInputAST)
        {
            if (!forceExecutionRequested || !modifiedASTList.Any() || modifiedInputAST.Any())
            {
                return null;
            }

            Subtree cachedSubTree;
            if (!currentSubTreeList.TryGetValue(subtree.GUID, out cachedSubTree) || cachedSubTree.AstNodes == null)
            {
                return null;
            }

            // Each cached statement is matched at most once, so identical statements in the subtree
            // (for example two "t = 1") map to different cached nodes and all of them are deactivated.
            var unmatchedCachedNodes = cachedSubTree.AstNodes.OfType<BinaryExpressionNode>().ToList();
            var orderedAstList = new List<AssociativeNode>();
            var replacedCachedNodes = new List<AssociativeNode>();
            bool modifiedSeen = false;
            bool unchangedAfterModified = false;

            foreach (var node in subtree.AstNodes)
            {
                if (modifiedASTList.Any(m => ReferenceEquals(m, node)))
                {
                    modifiedSeen = true;
                    orderedAstList.Add(node);
                    continue;
                }

                // Unchanged function definitions stay as they are; only statements execute in order.
                if (!(node is BinaryExpressionNode))
                {
                    continue;
                }

                int cachedIndex = unmatchedCachedNodes.FindIndex(c => AreAstNodesContentEqual(c, node));
                if (cachedIndex < 0)
                {
                    // An unchanged statement with no cached node left to match. Recompiling without it
                    // would drop it, so leave the subtree to the normal path.
                    System.Diagnostics.Debug.WriteLine(
                        "LiveRunner: no cached statement left to match in subtree " + subtree.GUID +
                        "; statement-order recompile skipped.");
                    return null;
                }
                var cachedNode = unmatchedCachedNodes[cachedIndex];
                unmatchedCachedNodes.RemoveAt(cachedIndex);

                unchangedAfterModified |= modifiedSeen;
                replacedCachedNodes.Add(cachedNode);

                // Clone rather than compile the cached object: the compiler writes back to the ASTs it is
                // given, and the cached object must stay intact for later delta comparisons. The clone keeps
                // the guid, OriginalAstID and ExpressionUID, so deactivation and dirty-marking still match.
                var clone = (BinaryExpressionNode)NodeUtils.Clone(cachedNode);
                clone.guid = subtree.GUID;
                clone.IsInputExpression = subtree.IsInput;
                SetNestedLanguageBlockASTGuids(subtree.GUID, new List<ProtoCore.AST.Node>() { clone });
                orderedAstList.Add(clone);
            }

            if (!unchangedAfterModified)
            {
                return null;
            }

            csData.RemovedBinaryNodesFromModification.AddRange(replacedCachedNodes);
            return orderedAstList;
        }

        /// <param name="modifiedSubTrees">The modified subtrees.</param>
        /// <param name="recompiledInStatementOrder">
        /// Set when <see cref="GetForceExecutedSubtreeInStatementOrder"/> recompiled a subtree, so the
        /// caller puts the added and modified statements in dependency order (DYN-11168).
        /// </param>
        private IEnumerable<AssociativeNode> GetDeltaAstListModified(List<Subtree> modifiedSubTrees,
            out bool recompiledInStatementOrder)
        {
            recompiledInStatementOrder = false;
            var deltaAstList = new List<AssociativeNode>();
            csData.RemovedBinaryNodesFromModification = new List<AssociativeNode>();
            csData.ModifiedNodesForRuntimeSetValue = new List<AssociativeNode>();
            csData.RemovedFunctionDefNodesFromModification = new List<AssociativeNode>();
            csData.ModifiedFunctions = new List<AssociativeNode>();
            csData.ForceExecuteASTList = new List<AssociativeNode>();
            csData.ModifiedNestedLangBlock = new List<AssociativeNode>();

            if (modifiedSubTrees == null)
            {
                return deltaAstList;
            }

            //Redefinition of input nodes can only be processed when all the modified nodes are input nodes.
            var redefinitionAllowed = true;
            foreach (var modifiedSubTree in modifiedSubTrees)
            {
                if (!modifiedSubTree.IsInput)
                {
                    redefinitionAllowed = false;
                    break;
                }
            }

            // When any non-input subtree has structural changes (e.g. a reconnect), delta
            // compilation recompiles that node at a new, higher PC. Unchanged downstream nodes
            // keep their old, lower PCs. ApplyUpdate then finds them first (lower PC = earlier
            // in the graph list) and runs them with stale upstream values, then the upstream
            // node executes and marks them dirty again — causing each downstream node to execute
            // twice. To prevent this, force-recompile all unchanged non-input subtrees so they
            // receive new, higher PCs that respect the topological execution order.
            // Precompute structural-change status once per subtree; reused in the loop below
            // to avoid recomputing the (ToString-based) comparison for each unchanged subtree.
            var nonInputStructurallyChanged = new HashSet<Guid>();
            foreach (var st in modifiedSubTrees)
            {
                if (!st.IsInput && SubtreeHasActualChanges(st))
                    nonInputStructurallyChanged.Add(st.GUID);
            }
            bool anyNonInputActuallyModified = nonInputStructurallyChanged.Count > 0;

            for (int n = 0; n < modifiedSubTrees.Count(); ++n)
            {
                var modifiedSubTree = modifiedSubTrees[n];

                if (modifiedSubTree.AstNodes == null)
                {
                    continue;
                }

                if (modifiedSubTree.DeltaComputation)
                {
                    // Read before GetModifiedNodes, which clears ForceExecution when it finds a new
                    // statement (today on its own copy of the struct, so the caller does not see it).
                    bool forceExecutionRequested = modifiedSubTree.ForceExecution;

                    // Get modified statements
                    List<AssociativeNode> modifiedInputAST;
                    var modifiedASTList = GetModifiedNodes(modifiedSubTree, redefinitionAllowed, out modifiedInputAST);
                    csData.ModifiedNodesForRuntimeSetValue.AddRange(modifiedInputAST);

                    // Set when the force-recompile path below replaces this subtree's cached graph
                    // nodes, so UpdateCachedASTList knows not to also force-execute them.
                    bool subtreeWasForceRecompiled = false;

                    // If another non-input subtree was structurally modified and this non-input
                    // subtree appears unchanged, force-recompile it so its new graph node lands
                    // at a PC higher than the recompiled upstream node. Also deactivate the old
                    // graph nodes so they do not co-execute with the new ones in ApplyUpdate.
                    if (!modifiedSubTree.IsInput && anyNonInputActuallyModified
                        && !modifiedASTList.Any() && !modifiedInputAST.Any()
                        && !nonInputStructurallyChanged.Contains(modifiedSubTree.GUID))
                    {
                        Subtree cachedSubTree;
                        if (currentSubTreeList.TryGetValue(modifiedSubTree.GUID, out cachedSubTree)
                            && cachedSubTree.AstNodes != null)
                        {
                            var cachedBinaryNodes = cachedSubTree.AstNodes.OfType<BinaryExpressionNode>().ToList();
                            // Deactivate the old graph nodes so they are replaced by freshly compiled ones.
                            // These originals stay untouched: DeactivateGraphnodes/ReActivateGraphNodesInCycle
                            // only read OriginalAstID, which clones preserve, so deactivation still matches.
                            csData.RemovedBinaryNodesFromModification.AddRange(cachedBinaryNodes);
                            subtreeWasForceRecompiled = cachedBinaryNodes.Count > 0;
                            // Clone before stamping/injecting. cachedBinaryNodes are the live objects held in
                            // currentSubTreeList; mutating them or handing them to the compiler (which writes
                            // back UIDs and SSA-transforms in place) would corrupt the cached subtree and leak
                            // into the next delta compile. The copy constructor preserves guid, OriginalAstID
                            // and ExpressionUID, so the clone compiles identically to the original object.
                            foreach (var bnode in cachedBinaryNodes)
                            {
                                var clone = (BinaryExpressionNode)NodeUtils.Clone(bnode);
                                // Stamp the GUID and inject directly into the delta list so the compiler
                                // assigns new, higher PCs — keeping modifiedASTList empty so
                                // UpdateCachedASTList does not see these as modifications and double
                                // the cached AST list.
                                clone.guid = modifiedSubTree.GUID;
                                clone.IsInputExpression = false;
                                SetNestedLanguageBlockASTGuids(modifiedSubTree.GUID, new List<ProtoCore.AST.Node>() { clone });
                                deltaAstList.Add(clone);
                            }
                        }
                    }

                    // If this subtree is force-executed and gained statements ahead of unchanged ones,
                    // recompile it in statement order instead (DYN-11168).
                    var orderedAstList = GetForceExecutedSubtreeInStatementOrder(
                        modifiedSubTree, forceExecutionRequested, modifiedASTList, modifiedInputAST);
                    if (orderedAstList != null)
                    {
                        subtreeWasForceRecompiled = true;
                        recompiledInStatementOrder = true;
                    }

                    modifiedSubTree.ModifiedAstNodes.Clear();
                    modifiedSubTree.ModifiedAstNodes.AddRange(modifiedASTList);
                    modifiedSubTree.ModifiedAstNodes.AddRange(modifiedInputAST);
                    deltaAstList.AddRange(orderedAstList ?? modifiedASTList);

                    foreach (AssociativeNode node in modifiedASTList)
                    {
                        var bnode = node as BinaryExpressionNode;
                        if (bnode != null)
                        {
                            bnode.guid = modifiedSubTrees[n].GUID;
                            bnode.IsInputExpression = modifiedSubTrees[n].IsInput;
                        }
                        SetNestedLanguageBlockASTGuids(modifiedSubTree.GUID, new List<ProtoCore.AST.Node>() { bnode });
                    }
                    // Handle modified primitives
                    foreach (AssociativeNode node in modifiedInputAST)
                    {
                        var bnode = node as BinaryExpressionNode;
                        Validity.Assert(bnode != null);
                        
                        bnode.guid = modifiedSubTrees[n].GUID;
                        bnode.IsInputExpression = true;
                    }
                    UpdateCachedASTList(modifiedSubTree, modifiedSubTree.ModifiedAstNodes,
                        subtreeWasForceRecompiled, keepStatementOrder: orderedAstList != null);
                }
                else
                {
                    // No delta computation.
                    // Right now it is only disabled for code block node, but we may
                    // completely disable it. Details about why doing so:
                    // https://github.com/DynamoDS/Dynamo/pull/7282
                    Subtree oldSubTree;
                    List<AssociativeNode> deletedExpressions = new List<AssociativeNode>();
                    if (currentSubTreeList.TryGetValue(modifiedSubTree.GUID, out oldSubTree) && oldSubTree.AstNodes != null)
                    {
                        csData.RemovedFunctionDefNodesFromModification.AddRange(oldSubTree.AstNodes.Where(f => f is FunctionDefinitionNode));
                        deletedExpressions.AddRange(oldSubTree.AstNodes);
                        var nullNodes = BuildNullAssignments(deletedExpressions, modifiedSubTree.GUID);
                        deltaAstList.AddRange(nullNodes);
                    }
                    currentSubTreeList.Remove(modifiedSubTree.GUID);

                    core.BuildStatus.ClearWarningsForGraph(modifiedSubTree.GUID);
                    runtimeCore.RuntimeStatus.ClearWarningsForGraph(modifiedSubTree.GUID);
                    csData.DeletedBinaryExprASTNodes.AddRange(deletedExpressions);

                    currentSubTreeList.Add(modifiedSubTree.GUID, modifiedSubTree);
                    deltaAstList.AddRange(modifiedSubTree.AstNodes);

                    foreach (AssociativeNode node in modifiedSubTree.AstNodes)
                    {
                        var bnode = node as BinaryExpressionNode;
                        if (bnode != null)
                        {
                            bnode.guid = modifiedSubTree.GUID;
                        }

                        SetNestedLanguageBlockASTGuids(modifiedSubTree.GUID, new List<ProtoCore.AST.Node>() { bnode });
                    }

                    var modifiedFunctions = modifiedSubTree.AstNodes.Where(f => f is FunctionDefinitionNode);
                    csData.ModifiedFunctions.AddRange(modifiedFunctions);
                }
            }

            return deltaAstList;
        }

        /// <summary>
        /// Collects the names of the identifiers an AST reads.
        /// </summary>
        /// <remarks>
        /// Errs on the side of collecting too much: a function body's local names are collected too. An
        /// extra name can only add an ordering constraint, never reorder statements that do not depend on
        /// each other. Imperative language blocks are not visited.
        /// </remarks>
        private sealed class IdentifierNameCollector : ProtoCore.SyntaxAnalysis.AssociativeAstVisitor
        {
            public readonly HashSet<string> Names = new HashSet<string>();

            public override bool VisitIdentifierNode(IdentifierNode node)
            {
                if (!string.IsNullOrEmpty(node.Value))
                {
                    Names.Add(node.Value);
                }
                node.ArrayDimensions?.Accept(this);
                return true;
            }

            public override bool VisitTypedIdentifierNode(TypedIdentifierNode node)
            {
                return VisitIdentifierNode(node);
            }

            public override bool VisitGroupExpressionNode(GroupExpressionNode node)
            {
                node.Expression?.Accept(this);
                node.ArrayDimensions?.Accept(this);
                return true;
            }

            public override bool VisitUnaryExpressionNode(UnaryExpressionNode node)
            {
                node.Expression?.Accept(this);
                return true;
            }

            public override bool VisitFunctionDotCallNode(FunctionDotCallNode node)
            {
                node.FunctionCall?.Accept(this);
                if (node.Arguments != null)
                {
                    foreach (var argument in node.Arguments)
                    {
                        argument?.Accept(this);
                    }
                }
                return true;
            }

            public override bool VisitFunctionDefinitionNode(FunctionDefinitionNode node)
            {
                if (node.FunctionBody?.Body != null)
                {
                    foreach (var statement in node.FunctionBody.Body)
                    {
                        statement?.Accept(this);
                    }
                }
                return true;
            }
        }

        /// <summary>
        /// Reorders a delta AST list so each subtree's statements come after the statements of the
        /// subtrees whose variables they read (DYN-11168).
        /// </summary>
        /// <remarks>
        /// Each subtree's statements are contiguous in the list and carry the subtree's guid, so the list
        /// is split into runs of consecutive statements with the same guid; anything without a guid (a
        /// function definition) stays with the run before it.
        ///
        /// A run depends on every other run that defines a variable it reads. When two runs define the
        /// same variable, the later one depends on the earlier one, so their relative order is kept.
        ///
        /// The runs are then sorted stably with Kahn's algorithm, always taking the earliest run whose
        /// dependencies are all placed, so independent subtrees keep their order. If the dependencies form
        /// a cycle, the earliest unplaced run is taken and the cycle is logged. With an index from each
        /// variable to the runs that define it, this takes O((runs + dependencies) log runs).
        /// </remarks>
        internal static List<AssociativeNode> OrderSubtreesByDependency(List<AssociativeNode> deltaAstList)
        {
            var runs = new List<List<AssociativeNode>>();
            Guid? currentGuid = null;
            foreach (var node in deltaAstList)
            {
                var bnode = node as BinaryExpressionNode;
                if (runs.Count == 0 || (bnode != null && bnode.guid != currentGuid))
                {
                    runs.Add(new List<AssociativeNode>());
                    if (bnode != null)
                    {
                        currentGuid = bnode.guid;
                    }
                }
                runs[runs.Count - 1].Add(node);
            }

            int runCount = runs.Count;
            if (runCount < 2)
            {
                return deltaAstList;
            }

            // The names each run reads, and the runs that define each name, in list order.
            var readsByRun = new List<HashSet<string>>(runCount);
            var definersByName = new Dictionary<string, List<int>>();
            for (int i = 0; i < runCount; i++)
            {
                var collector = new IdentifierNameCollector();
                var definedNames = new HashSet<string>();
                foreach (var node in runs[i])
                {
                    if (node is BinaryExpressionNode bnode)
                    {
                        if (bnode.LeftNode is IdentifierNode lhs && !string.IsNullOrEmpty(lhs.Value))
                        {
                            definedNames.Add(lhs.Value);
                        }
                        bnode.RightNode?.Accept(collector);
                    }
                    else
                    {
                        // Function definitions: collect the names their bodies read.
                        node?.Accept(collector);
                    }
                }
                readsByRun.Add(collector.Names);

                foreach (var name in definedNames)
                {
                    if (!definersByName.TryGetValue(name, out var definers))
                    {
                        definers = new List<int>();
                        definersByName.Add(name, definers);
                    }
                    definers.Add(i);
                }
            }

            var predecessors = new HashSet<int>[runCount];
            var successors = new List<int>[runCount];
            for (int i = 0; i < runCount; i++)
            {
                predecessors[i] = new HashSet<int>();
                successors[i] = new List<int>();
            }

            void AddDependency(int from, int to)
            {
                if (from != to && predecessors[to].Add(from))
                {
                    successors[from].Add(to);
                }
            }

            // Read after write: a run comes after the runs that define what it reads.
            for (int i = 0; i < runCount; i++)
            {
                foreach (var name in readsByRun[i])
                {
                    if (definersByName.TryGetValue(name, out var definers))
                    {
                        foreach (var definer in definers)
                        {
                            AddDependency(definer, i);
                        }
                    }
                }
            }

            // Write after write: runs that define the same name keep their relative order.
            foreach (var definers in definersByName.Values)
            {
                for (int k = 1; k < definers.Count; k++)
                {
                    AddDependency(definers[k - 1], definers[k]);
                }
            }

            var remainingDependencies = new int[runCount];
            var ready = new SortedSet<int>();
            for (int i = 0; i < runCount; i++)
            {
                remainingDependencies[i] = predecessors[i].Count;
                if (remainingDependencies[i] == 0)
                {
                    ready.Add(i);
                }
            }

            var ordered = new List<AssociativeNode>(deltaAstList.Count);
            var placed = new bool[runCount];
            int earliestUnplaced = 0;
            for (int count = 0; count < runCount; count++)
            {
                int next;
                if (ready.Count > 0)
                {
                    next = ready.Min;
                    ready.Remove(next);
                }
                else
                {
                    // Every unplaced run waits on another: the dependencies form a cycle.
                    while (placed[earliestUnplaced])
                    {
                        earliestUnplaced++;
                    }
                    next = earliestUnplaced;
                    System.Diagnostics.Debug.WriteLine(
                        "LiveRunner: dependency cycle among " + (runCount - count) +
                        " subtrees while ordering the delta AST list; keeping their original order.");
                }

                placed[next] = true;
                ordered.AddRange(runs[next]);
                foreach (var successor in successors[next])
                {
                    if (!placed[successor] && --remainingDependencies[successor] == 0)
                    {
                        ready.Add(successor);
                    }
                }
            }
            return ordered;
        }

        public List<AssociativeNode> GetDeltaASTList(GraphSyncData syncData)
        {
            csData = new ChangeSetData();
            var finalDeltaAstList = new List<AssociativeNode>();

            var deletedDeltaAsts = GetDeltaAstListDeleted(syncData.DeletedSubtrees);
            finalDeltaAstList.AddRange(deletedDeltaAsts);

            var addedDeltaAsts = GetDeltaAstListAdded(syncData.AddedSubtrees);
            bool recompiledInStatementOrder;
            var modifiedDeltaAsts = GetDeltaAstListModified(syncData.ModifiedSubtrees, out recompiledInStatementOrder);

            var addedAndModifiedAsts = addedDeltaAsts.Concat(modifiedDeltaAsts).ToList();

            // A subtree recompiled in statement order gets new, higher PCs. A subtree that reads its
            // variables and comes earlier in the list - a newly added node, or one already pending from an
            // earlier edit - would run, then be marked dirty and run again. So put the added and modified
            // statements in dependency order. Deletions stay first. Only done after such a recompile, so
            // other syncs are unchanged (DYN-11168).
            if (recompiledInStatementOrder)
            {
                addedAndModifiedAsts = OrderSubtreesByDependency(addedAndModifiedAsts);
            }
            finalDeltaAstList.AddRange(addedAndModifiedAsts);

            csData.ContainsDeltaAST = finalDeltaAstList.Any();
            return finalDeltaAstList;
        }

        /// <summary>
        ///             
        /// Handle instances of redefining the lhs of an expression
        /// Given:
        ///      a = p.x -> b = p.x
        /// In such a scenario, the new expression 'b = p.x' must inherit the previous expression id of a = p.x
        /// </summary>
        /// <param name="newNode"></param>
        /// <param name="cachedASTList"></param>
        private void HandleRedefinedLHS(BinaryExpressionNode newNode, List<AssociativeNode> cachedASTList)
        {
            //
            // Note that after SSA is applied, the expression:
            //      a = p.x 
            // transforms to: 
            //      t0 = p
            //      t1 = t0.x
            //      a = t1
            //      
            // And the expression:
            //      b = p.x 
            // transforms to: 
            //      t0 = p
            //      t1 = t0.x
            //      b = t1
            //
            // As such we only need to update the expression id of 'b = t1' to inherit the expression id of 'a = t1'
            //
            if (null != newNode)
            {
                IdentifierNode rnode = newNode.RightNode as IdentifierNode;
                if (null != rnode)
                {
                    foreach (AssociativeNode prevNode in cachedASTList)
                    {
                        BinaryExpressionNode prevBinaryNode = prevNode as BinaryExpressionNode;
                        if (null != prevBinaryNode)
                        {
                            IdentifierNode prevIdent = prevBinaryNode.LeftNode as IdentifierNode;
                            if (null != prevIdent)
                            {
                                if (prevIdent.Equals(rnode))
                                {
                                    newNode.InheritID(prevBinaryNode.ID);
                                    newNode.ExpressionUID = prevBinaryNode.ExpressionUID;
                                }
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Returns the only the modified nodes from the subtree by checking of the previous cached instance
        /// </summary>
        /// <param name="subtree"></param>
        /// <returns></returns>
        private List<AssociativeNode> GetModifiedNodes(Subtree subtree, bool redefinitionAllowed, out List<AssociativeNode> modifiedInputAST)
        {
            modifiedInputAST = new List<AssociativeNode>();
            Subtree st;
            if (!currentSubTreeList.TryGetValue(subtree.GUID, out st) || st.AstNodes == null)
            {
                // If the subtree was not cached, it means the cache was delted
                // This means the current subtree is all modified
                return subtree.AstNodes;
            }

            // We want to process only modified statements
            // If the AST is identical to an existing AST in the same GUID, it means it was not modified
            var modifiedASTList = new List<AssociativeNode>();
            foreach (AssociativeNode node in subtree.AstNodes)
            {
                // Check if node exists in the prev AST list
                bool nodeFound = false;
                foreach (AssociativeNode prevNode in st.AstNodes)
                {
                    if (AreAstNodesContentEqual(prevNode, node))
                    {
                        nodeFound = true;
                        break;
                    }
                }

                if (!nodeFound)
                {
                    // At this point, the ast was determined to have been modified
                    // It can then be handled normally regardless of its ForceExecution state
                    subtree.ForceExecution = false;

                    //search the cached subtree(node's asts) for a binary expression containing a matching LHS identifer node.
                    //we can currently only apply input optimizations if the previous assignment was also from a primitive.
                    BinaryExpressionNode prevBNE = null;
                    var bne = node as BinaryExpressionNode;
                    if (bne != null){
                        foreach (var prevNode in st.AstNodes)
                        {
                            if(prevNode is BinaryExpressionNode PrevNodeBNE && PrevNodeBNE.LeftNode is IdentifierNode prevId &&
                                bne.LeftNode is IdentifierNode curId && prevId.Value == curId.Value)
                            {
                                prevBNE = PrevNodeBNE;
                                break;
                            }
                        }
                    }

                    //Check if the subtree (ie a node in graph) is an input and has primitive Right hand Node type, also
                    //ensure that the previous RHS of this assignment was a primitive value, or we'll have generated incorrect instructions.
                    if (redefinitionAllowed && st.IsInput && bne != null && CoreUtils.IsPrimitiveASTNode(bne.RightNode)
                        && (prevBNE == null || CoreUtils.IsPrimitiveASTNode(prevBNE.RightNode)))
                    {
                        // An input node is not re-compiled and executed
                        // It is handled by the ChangeSetApply by re-executing the modified node with the updated changes
                        modifiedInputAST.Add(node);
                    }
                    else
                    {
                        modifiedASTList.Add(node);
                        var bnode = node as BinaryExpressionNode;
                        if (null != bnode)
                        {
                            if (bnode.RightNode is LanguageBlockNode)
                            {
                                csData.ModifiedNestedLangBlock.Add(bnode);
                            }
                            else if (bnode.LeftNode is IdentifierNode)
                            {
                                string lhsName = (bnode.LeftNode as IdentifierNode).Name;
                                Validity.Assert(!string.IsNullOrEmpty(lhsName));
                                if (CoreUtils.IsSSATemp(lhsName))
                                {
                                    // If the lhs of this binary expression is an SSA temp, and it existed in the lhs of any cached nodes, 
                                    // this means that it was a modified variable within the previous expression.
                                    // Inherit its expression ID 
                                    foreach (AssociativeNode prevNode in st.AstNodes)
                                    {
                                        var prevBinaryNode = prevNode as BinaryExpressionNode;
                                        if (null != prevBinaryNode)
                                        {
                                            var prevIdent = prevBinaryNode.LeftNode as IdentifierNode;
                                            if (null != prevIdent)
                                            {
                                                if (prevIdent.Equals(bnode.LeftNode as IdentifierNode))
                                                {
                                                    bnode.InheritID(prevBinaryNode.ID);
                                                    bnode.ExpressionUID = prevBinaryNode.ExpressionUID;
                                                }
                                            }
                                        }
                                    }
                                }
                                else
                                {
                                    // Handle re-defined lhs expressions
                                    HandleRedefinedLHS(bnode, st.AstNodes);
                                }
                            }
                        }
                    }
                }
            }
            return modifiedASTList;
        }

        /// <summary>
        /// Returns the ASTs from the previous list that no longer exist in the new list
        /// </summary>
        /// <param name="prevASTList"></param>
        /// <param name="newASTList"></param>
        /// <returns></returns>
        private List<AssociativeNode> GetInactiveASTList(List<AssociativeNode> prevASTList, List<AssociativeNode> newASTList)
        {
            List<AssociativeNode> removedList = new List<AssociativeNode>();
            foreach (AssociativeNode prevNode in prevASTList)
            {
                bool prevNodeFoundInNewList = false;
                foreach (AssociativeNode newNode in newASTList)
                {
                    if (AreAstNodesContentEqual(prevNode, newNode))
                    {
                        // prev node still exists in the new list
                        prevNodeFoundInNewList = true;
                        break;
                    }
                }

                if (!prevNodeFoundInNewList)
                {
                    removedList.Add(prevNode);
                }
            }
            return removedList;
        }

        /// <summary>
        /// Returns the ASTs from the previous list that that still exist in the new list
        /// </summary>
        /// <param name="prevASTList"></param>
        /// <param name="newASTList"></param>
        /// <returns></returns>
        private List<AssociativeNode> GetUnmodifiedASTList(List<AssociativeNode> prevASTList, List<AssociativeNode> newASTList)
        {
            List<AssociativeNode> existingList = new List<AssociativeNode>();
            foreach (AssociativeNode prevNode in prevASTList)
            {
                foreach (AssociativeNode newNode in newASTList)
                {
                    if (AreAstNodesContentEqual(prevNode, newNode))
                    {
                        existingList.Add(prevNode);
                        break;
                    }
                }
            }
            return existingList;
        }

        private bool CompileToSSA(Guid guid, List<AssociativeNode> astList, out List<AssociativeNode> ssaAstList)
        {
            core.Options.GenerateSSA = true;
            core.ResetSSASubscript(guid, 0);
            ProtoAssociative.CodeGen codegen = new ProtoAssociative.CodeGen(core, null);
            ssaAstList = new List<AssociativeNode>();
            ssaAstList = codegen.EmitSSA(astList);
            return true;
        }

        /// <summary>
        /// Creates a list of null assignment statements where the lhs is retrieved from an ast list.
        /// Any expressions which are not assignments are not modified.
        /// </summary>
        /// <param name="astList"></param>
        /// <returns></returns>
        private List<BinaryExpressionNode> BuildNullAssignments(List<AssociativeNode> astList, Guid guid)
        {
            var astNodeList = new List<BinaryExpressionNode>();
            if (astList == null)
            {
                return astNodeList;
            }

            Stack<AssociativeNode> workingStack = new Stack<AssociativeNode>(astList);
            while (workingStack.Any())
            {
                var bNode = workingStack.Pop() as BinaryExpressionNode;
                if (bNode == null || bNode.Optr != Operator.assign)
                {
                    continue;
                }

                IdentifierNode leftNode = bNode.LeftNode as IdentifierNode;
                if (leftNode == null || leftNode.ArrayDimensions != null)
                {
                    continue;
                }
                
                var nullAssignment = AstFactory.BuildAssignment(leftNode, AstFactory.BuildNullNode());
                nullAssignment.guid = guid;
                astNodeList.Add(nullAssignment);

                if (bNode.RightNode is BinaryExpressionNode)
                {
                    workingStack.Push(bNode.RightNode);
                }
            }

            return astNodeList;
        }
    }

    public interface ILiveRunner
    {
        ProtoCore.Core Core { get; }
        ProtoCore.RuntimeCore RuntimeCore { get; }

        #region Synchronous call
        void UpdateGraph(GraphSyncData syncData);
        List<Guid> PreviewGraph(GraphSyncData syncData);
        ProtoCore.Mirror.RuntimeMirror InspectNodeValue(string nodeName);

        void UpdateGraph(AssociativeNode astNode);
        #endregion

        void ResetVMAndResyncGraph(IEnumerable<string> libraries);
        void ReInitializeLiveRunner();
        IDictionary<Guid, List<ProtoCore.Runtime.WarningEntry>> GetRuntimeWarnings();
        IDictionary<Guid, List<ProtoCore.BuildData.WarningEntry>> GetBuildWarnings();
        IDictionary<Guid, List<ProtoCore.Runtime.InfoEntry>> GetRuntimeInfos();
        IEnumerable<Guid> GetExecutedAstGuids(Guid sessionID);
        void RemoveRecordedAstGuidsForSession(Guid SessionID);
    }

    public partial class LiveRunner : ILiveRunner, IDisposable
    {
        internal class DebugByteCodeMode : IDisposable
        {
            private TextWriter oldAsmOutput;
            private bool oldDumpByteCode;
            private bool oldVerbose;
            private ExecutionMode oldExecutionMode;

            private Core core;

            internal DebugByteCodeMode(Core core)
            {
                // Setup the log file location
                var logFolder = Path.Combine(Directory.GetCurrentDirectory(), "ByteCodeLogs");
                Directory.CreateDirectory(logFolder);
                var newWriter = File.CreateText(Path.Combine(logFolder, DateTime.Now.ToString("yyyy-MM-ddTHH-mm-ss-fff") + ".log"));

                // Store the old values
                oldAsmOutput = core.AsmOutput;
                oldDumpByteCode = core.Options.DumpByteCode;
                oldExecutionMode = core.Options.ExecutionMode;
                oldVerbose = core.Options.Verbose;

                // Set the overrides that enable byte code logging
                core.AsmOutput = newWriter;
                core.Options.DumpByteCode = true;
                core.Options.Verbose = true;
                core.Options.ExecutionMode = ExecutionMode.Serial;

                this.core = core;
            }

            public void Dispose()
            {
                // Close the current writer and restore old settings
                if (core != null)
                {
                    core.AsmOutput?.Close();

                    core.AsmOutput = oldAsmOutput;
                    core.Options.Verbose = oldVerbose;
                    core.Options.ExecutionMode = oldExecutionMode;
                    core.Options.DumpByteCode = oldDumpByteCode;
                }
            }
        }

        /// <summary>
        /// These are configuration parameters passed by host application to be 
        /// consumed by geometry library and persistent manager implementation. 
        /// </summary>
        public class Configuration
        {
            /// <summary>
            /// The configuration parameters that needs to be passed to
            /// different applications.
            /// </summary>
            private Dictionary<String, object> passThroughConfiguration;
            public IDictionary<string, object> PassThroughConfiguration
            {
                get
                {
                    return passThroughConfiguration;
                }
            }

            /// <summary>
            /// The path of the root graph/module
            /// </summary>
            public string RootModulePathName
            {
                get;
                set;
            }

            /// <summary>
            /// List of search directories to resolve any file reference
            /// </summary>
            private List<String> searchDirectories;
            public IList<string> SearchDirectories
            {
                get
                {
                    return searchDirectories;
                }
            }

            public Configuration()
            {
                passThroughConfiguration = new Dictionary<string, object>();
                searchDirectories = new List<string>();
                RootModulePathName = string.Empty;
            }
        }

        private ProtoScriptRunner runner;
        private Core runnerCore = null;
        public Core Core
        {
            get
            {
                return runnerCore;
            }
        }

        private ProtoCore.RuntimeCore runtimeCore = null;
        public ProtoCore.RuntimeCore RuntimeCore
        {
            get
            {
                return runtimeCore;
            }
            private set
            {
                runtimeCore = value;
            }
        }

        private Options coreOptions = null;
        private Configuration configuration = null;
        private int deltaSymbols = 0;
        private ProtoCore.CompileTime.Context staticContext = null;
        private readonly object mutexObject = new object();
        private ChangeSetComputer changeSetComputer;
        private ChangeSetApplier changeSetApplier;
        private Dictionary<Guid, List<Guid>> executedAstGuids = new Dictionary<Guid, List<Guid>>();
        private bool executionCancelled;

        public LiveRunner()
            : this(new Configuration())
        {
        }

        public LiveRunner(Configuration configuration)
        {
            this.configuration = configuration;

            runner = new ProtoScriptRunner();

            InitCore();

            staticContext = new ProtoCore.CompileTime.Context();

            changeSetComputer = new ChangeSetComputer(runnerCore, runtimeCore);
            changeSetApplier = new ChangeSetApplier();
        }

        public void Dispose()
        {
            Dispose(true);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (runnerCore != null)
                {
                    runnerCore.Cleanup();
                    runnerCore = null;
                }

                if (runtimeCore != null)
                {
                    runtimeCore.Cleanup();
                }
            }
        }

        private void InitCore()
        {
            coreOptions = new Options
            {
                IsDeltaExecution = true,
                BuildOptErrorAsWarning = true,
                ExecutionMode = ExecutionMode.Serial
            };

            runnerCore = new Core(coreOptions);

            runnerCore.Compilers.Add(ProtoCore.Language.Associative, new ProtoAssociative.Compiler(runnerCore));
            runnerCore.Compilers.Add(ProtoCore.Language.Imperative, new ProtoImperative.Compiler(runnerCore));

            runnerCore.Options.RootModulePathName = configuration.RootModulePathName;
            runnerCore.Options.IncludeDirectories = configuration.SearchDirectories.ToList();
            foreach (var item in configuration.PassThroughConfiguration)
            {
                runnerCore.Configurations[item.Key] = item.Value;
            }

            CreateRuntimeCore();
        }

        /// <summary>
        /// Cretes a new instance of the RuntimeCore object
        /// </summary>
        private void CreateRuntimeCore()
        {
            runtimeCore = new ProtoCore.RuntimeCore(runnerCore.Heap, runnerCore.Options);
        }

        /// <summary>
        /// Setup the RuntimeCore for the next execution cycle
        /// </summary>
        private void SetupRuntimeCoreForExecution(bool isCodeCompiled)
        {
            // runnerCore.GlobOffset is the number of global symbols that need to be allocated on the stack
            // The argument to Reallocate is the number of ONLY THE NEW global symbols as the stack needs to accomodate this delta
            int globalStackFrameSize = runnerCore.GlobOffset - deltaSymbols;

            // If there are lesser symbols to allocate for this run, then it means nodes were deleted.
            // We just leave them in the global stack as no symbols point to this memory location in the stack anyway
            // This will be addressed when instruction cache is optimized
            runtimeCore.SetupForExecution(runnerCore, globalStackFrameSize);
            if (isCodeCompiled)
            {
                runtimeCore.SetupStartPC();
            }
          
            // Store the current number of global symbols
            deltaSymbols = runnerCore.GlobOffset;
        }

        /// <summary>
        /// Inspects the VM for the value of a node given its variable name. 
        /// As opposed to QueryNodeValue, this does not use the Expression Interpreter
        /// This will block until the value is available.
        /// It will only serviced when all ASync calls have been completed
        /// </summary>
        /// <param name="nodeId"></param>
        /// <returns></returns>
        ///
        public ProtoCore.Mirror.RuntimeMirror InspectNodeValue(string nodeName)
        {
            lock (mutexObject)
            {
                return Reflection.Reflect(nodeName, 0, runtimeCore, runnerCore);
            }
        }

        /// <summary>
        /// This API needs to be called for every delta AST preview
        /// </summary>
        /// <param name="syncData"></param>
        public List<Guid> PreviewGraph(GraphSyncData syncData)
        {
            lock (mutexObject)
            {
                return PreviewInternal(syncData);
            }
        }

        /// <summary>
        /// This API needs to be called for every delta AST execution
        /// </summary>
        /// <param name="syncData"></param>
        public void UpdateGraph(GraphSyncData syncData)
        {
            lock (mutexObject)
            {
                SynchronizeInternal(syncData);
            }
        }

        /// <summary>
        /// Called for delta execution of AST node input
        /// </summary>
        /// <param name="astNode"></param>
        public void UpdateGraph(AssociativeNode astNode)
        {
            CodeBlockNode cNode = astNode as CodeBlockNode;
            if (cNode != null)
            {
                List<AssociativeNode> astList = cNode.Body;
                List<Subtree> addedList = new List<Subtree>();
                addedList.Add(new Subtree(astList, System.Guid.NewGuid()));
                GraphSyncData syncData = new GraphSyncData(null, addedList, null);

                UpdateGraph(syncData);
            }
            else if (astNode is AssociativeNode)
            {
                List<AssociativeNode> astList = new List<AssociativeNode>();
                astList.Add(astNode);
                List<Subtree> addedList = new List<Subtree>();
                addedList.Add(new Subtree(astList, System.Guid.NewGuid()));
                GraphSyncData syncData = new GraphSyncData(null, addedList, null);

                UpdateGraph(syncData);
            }
            else
            {
                throw new NotImplementedException();
            }

        }

        #region Internal Implementation

        private bool Compile(List<AssociativeNode> astList, Core targetCore)
        {
            bool succeeded = runner.CompileAndGenerateExe(astList, targetCore, new ProtoCore.CompileTime.Context());
            if (succeeded)
            {
                // Update the symbol tables
                // TODO Jun: Expand to accomoadate the list of symbols
                staticContext.symbolTable = targetCore.DSExecutable.runtimeSymbols[0];
            }
            return succeeded;
        }

        private void Execute(bool isCodeCompiled)
        {
            try
            {
                SetupRuntimeCoreForExecution(isCodeCompiled);
                if (isCodeCompiled)
                {
                    // If isCodeCompiled is false, nothing to execute but still
                    // bounce and push stack frame. Need to investigate why 
                    // previouslsy ExecuteLive() is called when isCodeCompiled is
                    // false.
                    runner.ExecuteLive(runnerCore, runtimeCore);
                }
            }
            catch (ProtoCore.Exceptions.ExecutionCancelledException)
            {
                executionCancelled = true;
                runtimeCore.Cleanup();
                ReInitializeLiveRunner();
            }
        }

        private bool CompileAndExecute(string code)
        {
            // TODO Jun: Revisit all the Compile functions and remove the blockId out argument
            bool succeeded = runner.CompileAndGenerateExe(code, runnerCore, new ProtoCore.CompileTime.Context());
            if (succeeded)
            {
                Execute(!string.IsNullOrEmpty(code));
            }
            return succeeded;
        }

        private bool CompileAndExecute(List<AssociativeNode> astList)
        {
            bool succeeded = false;
            if (astList.Any())
            {
                succeeded = Compile(astList, runnerCore);
            }

            if (succeeded)
            {
                Execute(astList.Count > 0);
            }
            return succeeded;
        }

        /// <summary>
        /// Functionalities applied to the VM after an execution cycle
        /// </summary>
        private void PostExecution()
        {
            if (executionCancelled) return;

            ApplyUpdate();
            SuppressResolvedUnboundVariableWarnings();
        }

        /// <summary>
        /// Removes all warnings that were initially unbound variables but were resolved at runtime
        /// </summary>
        private void SuppressResolvedUnboundVariableWarnings()
        {
            runnerCore.BuildStatus.RemoveUnboundVariableWarnings(runnerCore.DSExecutable.UpdatedSymbols);

            runnerCore.DSExecutable.UpdatedSymbols.Clear();
        }

        private void ForceGC()
        {
            var gcRoots = runtimeCore.CurrentExecutive.CurrentDSASMExec.CollectGCRoots();
            runtimeCore.RuntimeMemory.Heap.FullGC(gcRoots, runtimeCore.CurrentExecutive.CurrentDSASMExec);
        }

        private void ApplyUpdate()
        {
            if (ProtoCore.AssociativeEngine.Utils.IsGlobalScopeDirty(runnerCore.DSExecutable))
            {
                ResetForDeltaExecution();
                runnerCore.Options.ApplyUpdate = true;
                Execute(true);

                if (executionCancelled) return;

                // Execute() will push a stack frame in SetupAndBounceStackFrame().
                // In normal execution, that stack frame will pop in RETB. But in
                // ApplyUpdate(), there is no RETB instruction, so need to manually
                // cleanup stack frame.
                StackValue restoreFramePointer = runtimeCore.RuntimeMemory.GetAtRelative(ProtoCore.DSASM.StackFrame.FrameIndexFramePointer);
                runtimeCore.RuntimeMemory.FramePointer = (int)restoreFramePointer.IntegerValue;
                runtimeCore.RuntimeMemory.PopFrame(ProtoCore.DSASM.StackFrame.StackFrameSize);

                runtimeCore.CurrentExecutive.CurrentDSASMExec.PopInterpreterProps();
            }
            ForceGC();
        }

        /// <summary>
        /// Resets few states in the core to prepare the core for a new
        /// delta code compilation and execution
        /// </summary>
        private void ResetForDeltaExecution()
        {
            executionCancelled = false;
            runnerCore.ResetForDeltaExecution();
            runtimeCore.ResetForDeltaExecution();
        }

        /// <summary>
        /// Compiles and executes input script in delta execution mode
        /// </summary>
        /// <param name="code"></param>
        private void CompileAndExecuteForDeltaExecution(string code)
        {
            if (coreOptions.Verbose)
            {
                System.Diagnostics.Debug.WriteLine("SyncInternal => " + code);
            }

            ResetForDeltaExecution();
            CompileAndExecute(code);
            PostExecution();
        }

        private void CompileAndExecuteForDeltaExecution(List<AssociativeNode> astList)
        {
            // Make a copy of the ASTs to be executed
            // We dont want the compiler to modify the ASTs cached in the liverunner
            List<AssociativeNode> dispatchASTList = new List<AssociativeNode>();
            foreach (AssociativeNode astNode in astList)
            {
                AssociativeNode newNode = NodeUtils.Clone(astNode);
                dispatchASTList.Add(newNode);
            }

            if (coreOptions.Verbose)
            {
                string code = DebugCodeEmittedForDeltaAst(dispatchASTList);
                System.Diagnostics.Debug.WriteLine(code);
            }

            ResetForDeltaExecution();
            CompileAndExecute(dispatchASTList);
            PostExecution();
        }

        private List<Guid> PreviewInternal(GraphSyncData syncData)
        {
            var previewChangeSetComputer = changeSetComputer.Clone();

            // Get the list of ASTs that will be affected by syncData
            var previewAstList = previewChangeSetComputer.GetDeltaASTList(syncData);

            // Get the list of guid's affected by the astlist
            List<Guid> cbnGuidList = previewChangeSetComputer.EstimateNodesAffectedByASTList(previewAstList);

            var finalDeltaAstList = new List<AssociativeNode>();

            // Newly added nodes will not be in the VM yet.
            // So we need to add them to the preview list.
            var addCSComputer = changeSetComputer.Clone();

            var addedDeltaAsts = addCSComputer.GetDeltaAstListAdded(syncData.AddedSubtrees);
            foreach (AssociativeNode ast in addedDeltaAsts)
            {
                if (ast is BinaryExpressionNode bnode)
                {
                    if (!cbnGuidList.Contains(bnode.guid))
                    {
                        cbnGuidList.Add(bnode.guid);
                    }
                }
            }
            return cbnGuidList;
        }

        private void SynchronizeInternal(GraphSyncData syncData)
        {
            runnerCore.Options.IsDeltaCompile = true;

            if (syncData == null)
            {
                ResetForDeltaExecution();
                return;
            }

            using (DebugModes.IsEnabled("DumpByteCode") ? new DebugByteCodeMode(runnerCore) : null)
            {
                // Get AST list that need to be executed
                var finalDeltaAstList = changeSetComputer.GetDeltaASTList(syncData);

                //nodes which will be defined or redefined after compilation and execution
                var pendingUIDsForDeletion = syncData.DeletedNodeIDs.ToHashSet();

                // Prior to execution, apply state modifications to the VM given the delta AST's
                bool anyForcedExecutedNodes = changeSetComputer.csData.ForceExecuteASTList.Any();
                changeSetApplier.Apply(runnerCore, runtimeCore, changeSetComputer.csData);

                if (finalDeltaAstList.Any() || anyForcedExecutedNodes || changeSetComputer.csData.ModifiedNodesForRuntimeSetValue.Any())
                {
                    CompileAndExecuteForDeltaExecution(finalDeltaAstList);
                }

                var guids = runtimeCore.ExecutedAstGuids.ToList();
                executedAstGuids[syncData.SessionID] = guids;
                runtimeCore.RemoveExecutedAstGuids();

                // There should be a CodeBlock in CodeBlockList by now
                if (runnerCore.CodeBlockList.Any())
                {
                    var nodes = runnerCore.CodeBlockList[(int)Language.Associative].instrStream.dependencyGraph.GetGraphNodesAtScope(Constants.kInvalidPC, Constants.kInvalidPC);
                    //delete all nodes which were redefined. For those nodes that were defined for the first time, this will be a no-op
                    nodes.RemoveAll(x=>!x.isActive || pendingUIDsForDeletion.Contains(x.guid));
                }
            }
        }

        private void SynchronizeInternal(string code)
        {
            runnerCore.Options.IsDeltaCompile = true;

            if (string.IsNullOrEmpty(code))
            {
                ResetForDeltaExecution();
                return;
            }
            else
            {
                CompileAndExecuteForDeltaExecution(code);
            }
        }

        /// <summary>
        /// This is to be used for debugging only to check code emitted from delta AST input
        /// </summary>
        /// <param name="deltaAstList"></param>
        /// <returns></returns>
        private string DebugCodeEmittedForDeltaAst(List<AssociativeNode> deltaAstList)
        {
            var codeGen = new ProtoCore.CodeGenDS(deltaAstList);
            var code = codeGen.GenerateCode();
            return code;
        }

        /// <summary>
        /// Re-initializes the LiveRunner to reset the VM 
        /// Used temporarily when importing libraries on-demand during delta execution
        /// Will be deprecated once this is supported by the core language
        /// </summary>
        public void ReInitializeLiveRunner()
        {
            runner = new ProtoScriptRunner();
            deltaSymbols = 0;
            InitCore();
            staticContext = new ProtoCore.CompileTime.Context();
            changeSetComputer = new ChangeSetComputer(runnerCore, runtimeCore);
            CLRModuleType.ClearTypes();
        }

        /// <summary>
        /// This is called temporarily to reset the VM and recompile the entire graph with new import 
        /// statements whenever a node from a new library is added to the graph.
        /// TODO: It should not be needed once we have language support to insert import statements arbitrarily
        /// </summary>
        /// <param name="libraries"></param>
        /// <param name="syncData"></param>
        public void ResetVMAndResyncGraph(IEnumerable<string> libraries)
        {
            lock (mutexObject)
            {
                // Reset VM. This needs to be in mutex context as it turns DSExecutable null.
                ReInitializeLiveRunner();

                if (!libraries.Any())
                {
                    return;
                }

                // generate import node for each library in input list
                List<AssociativeNode> importNodes = new List<AssociativeNode>();
                foreach (string lib in libraries)
                {
                    ProtoCore.AST.AssociativeAST.ImportNode importNode = new ProtoCore.AST.AssociativeAST.ImportNode();
                    importNode.ModuleName = lib;

                    importNodes.Add(importNode);
                }
                ProtoCore.CodeGenDS codeGen = new ProtoCore.CodeGenDS(importNodes);
                string code = codeGen.GenerateCode();

                SynchronizeInternal(code);
            }
        }

        /// <summary>
        /// Returns runtime warnings.
        /// </summary>
        /// <returns></returns>
        public IDictionary<Guid, List<ProtoCore.Runtime.WarningEntry>> GetRuntimeWarnings()
        {
            var ret = new Dictionary<Guid, List<ProtoCore.Runtime.WarningEntry>>();
            if (runtimeCore == null)
                return ret;

            // Group all warnings by their expression ids, and only keep the last
            // warning for each expression, and then group by GUID.  
            var warnings = runtimeCore.RuntimeStatus
                                     .Warnings
                                     .Where(w => !w.GraphNodeGuid.Equals(Guid.Empty))
                                     .OrderBy(w => w.GraphNodeGuid)
                                     .GroupBy(w => w.GraphNodeGuid);

            foreach (var warningGroup in warnings)
            {
                Guid guid = warningGroup.FirstOrDefault().GraphNodeGuid;
                // If there are two warnings in the same expression, take the first one.
                var trimmedWarnings = warningGroup.OrderBy(w => w.ExpressionID)
                                                  .GroupBy(w => w.ExpressionID)
                                                  .Select(g => g.FirstOrDefault());
                ret[guid] = new List<ProtoCore.Runtime.WarningEntry>(trimmedWarnings);
            }

            return ret;
        }

        /// <summary>
        /// Returns runtime info.
        /// </summary>
        /// <returns></returns>
        public IDictionary<Guid, List<ProtoCore.Runtime.InfoEntry>> GetRuntimeInfos()
        {
            var ret = new Dictionary<Guid, List<ProtoCore.Runtime.InfoEntry>>();
            if (runtimeCore == null)
                return ret;

            // Group all infos by their expression ids, and only keep the last
            // warning for each expression, and then group by GUID.  
            var infos = runtimeCore.RuntimeStatus
                                     .Infos
                                     .Where(w => !w.GraphNodeGuid.Equals(Guid.Empty))
                                     .OrderBy(w => w.GraphNodeGuid)
                                     .GroupBy(w => w.GraphNodeGuid);

            foreach (var infoGroup in infos)
            {
                Guid guid = infoGroup.FirstOrDefault().GraphNodeGuid;
                // If there are two infos in the same expression, take the first one.
                var trimmedInfos = infoGroup.OrderBy(w => w.ExpressionID)
                                                  .GroupBy(w => w.ExpressionID)
                                                  .Select(g => g.FirstOrDefault());
                ret[guid] = new List<ProtoCore.Runtime.InfoEntry>(trimmedInfos);
            }

            return ret;
        }

        /// <summary>
        /// Returns build warnings.
        /// </summary>
        /// <returns></returns>
        public IDictionary<Guid, List<ProtoCore.BuildData.WarningEntry>> GetBuildWarnings()
        {
            var ret = new Dictionary<Guid, List<ProtoCore.BuildData.WarningEntry>>();
            if (runnerCore == null)
                return ret;

            // Group all warnings by their expression ids, and only keep the last
            // warning for each expression, and then group by GUID.  
            var warnings = runnerCore.BuildStatus
                                     .Warnings
                                     .Where(w => !w.GraphNodeGuid.Equals(Guid.Empty))
                                     .OrderBy(w => w.GraphNodeGuid)
                                     .GroupBy(w => w.GraphNodeGuid);

            foreach (var w in warnings)
            {
                Guid guid = w.FirstOrDefault().GraphNodeGuid;
                ret[guid] = new List<ProtoCore.BuildData.WarningEntry>(w);
            }

            return ret;
        }

        public IEnumerable<Guid> GetExecutedAstGuids(Guid sessionID)
        {
            List<Guid> guids = null;
            if (executedAstGuids.TryGetValue(sessionID, out guids))
            {
                return guids;
            }
            else
            {
                return new List<Guid>();
            }
        }

        public void RemoveRecordedAstGuidsForSession(Guid SessionID)
        {
            executedAstGuids.Remove(SessionID);
        }
        #endregion
    }

}
