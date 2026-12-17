using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProtoCore.AST.AssociativeAST;
using ProtoCore.DSASM;
using ProtoCore.Mirror;
using ProtoScript.Runners;
using ProtoTestFx.TD;
using System.IO;

namespace ProtoTest.LiveRunner
{
    class MicroFeatureTests : ProtoTestBase
    {
        private ProtoScript.Runners.LiveRunner liveRunner = null;
        private Random randomGen = new Random();

        public override void Setup()
        {
            base.Setup();
            liveRunner = new ProtoScript.Runners.LiveRunner();
            liveRunner.ResetVMAndResyncGraph(new List<string> { "FFITarget.dll" });
            runtimeCore = liveRunner.RuntimeCore;
        }

        public override void TearDown()
        {
            base.TearDown();
            liveRunner.Dispose();
        }

        private void UpdateDsInterpreter(string code)
        {
            Guid guid = Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            Subtree st = TestFrameWork.CreateSubTreeFromCode(guid, code);
            added.Add(st);
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
        }


        [Test]
        public void SimulateCBNExecution()
        {
            // DS code in a CBN node
            string code = @"a = 10;";
            
            // Generate a GUID for the CBN
            Guid guid = System.Guid.NewGuid();

            // Build data structure that contains the DS code in the CBN
            // This simulates Dynamo generating the CBN node data
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, code));
            var syncData = new GraphSyncData(null, added, null);

            // Sending the CBN node data to the VM
            // Execute the DS code
            liveRunner.UpdateGraph(syncData);

            // Verify the CBN result
            AssertValue("a", 10);
        }


        [Test]
        public void SimulateConnectedCBNExecution()
        {
            // Simulate 2 CBNs where one is connected to the other
            // [a = 1]----->[x = a]
            List<string> codes = new List<string>() 
            {
                @"a = 10;", // CBN 1 contents
                @"x = a;"   // CBN 2 contents
            };

            // Simulate 2 CBNs
            Guid cbnGuid1 = System.Guid.NewGuid(); 
            Guid cbnGuid2 = System.Guid.NewGuid(); 
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(cbnGuid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(cbnGuid2, codes[1]));
            var syncData = new GraphSyncData(null, added, null);

            // Sending the CBN node data to the VM
            // Execute the DS code
            liveRunner.UpdateGraph(syncData);

            // Verify the values of the variables in the CBNs
            AssertValue("a", 10);
            AssertValue("x", 10);
        }


        [Test]
        public void SimulateConnectedCBNReExecution()
        {
            // Simulate 2 CBNs where one is connected to the other
            // [a = 1]----->[x = a]
            //
            // Modify CBN 1
            // [a = 10]----->[x = a]
            List<string> codes = new List<string>() 
            {
                @"a = 10;", // CBN 1 contents
                @"x = a;",  // CBN 2 contents
                @"a = 20;"  // CBN 1 modified contents
            };

            // Simulate 2 CBNs
            Guid cbnGuid1 = System.Guid.NewGuid();
            Guid cbnGuid2 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(cbnGuid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(cbnGuid2, codes[1]));
            var syncData = new GraphSyncData(null, added, null);

            // Sending the CBN node data to the VM
            liveRunner.UpdateGraph(syncData);

            // Verify the values of the variables in the CBNs
            AssertValue("a", 10);
            AssertValue("x", 10);


            // Modify the CBN 1 only
            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(cbnGuid1, codes[2]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);

            // Sending the CBN node data to the VM
            liveRunner.UpdateGraph(syncData);

            // Verify that both variables have been modified
            AssertValue("a", 20);
            AssertValue("x", 20);
        }

        [Test]
        public void GraphILTest_Assign01()
        {
            // Build the AST trees
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.IntNode(10),
                ProtoCore.DSASM.Operator.assign);
            List<ProtoCore.AST.AssociativeAST.AssociativeNode> astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            astList.Add(assign);

            // Instantiate GraphSyncData
            List<Subtree> addedList = new List<Subtree>();
            addedList.Add(new Subtree(astList, System.Guid.NewGuid()));
            GraphSyncData syncData = new GraphSyncData(null, addedList, null);

            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
        }

        [Test]
        public void GraphILTest_Assign01_AstInput()
        {
            // Build the AST trees
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.IntNode(10),
                ProtoCore.DSASM.Operator.assign);
            List<ProtoCore.AST.AssociativeAST.AssociativeNode> astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            astList.Add(assign);

            // Update graph using AST node input
            liveRunner.UpdateGraph(assign);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
        }



        [Test]
        public void GraphILTest_Assign01a()
        {
            ////////////////////////////////////////////////////////////////////
            // Adds a node => a = 10;
            // Creates Subtree, Deletes the node,
            // Creates Subtree and sync data and executes it via delta execution
            ////////////////////////////////////////////////////////////////////

            // Build the AST trees
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.IntNode(10),
                ProtoCore.DSASM.Operator.assign);
            List<ProtoCore.AST.AssociativeAST.AssociativeNode> astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            astList.Add(assign);

            // Instantiate GraphSyncData
            List<Subtree> addedList = new List<Subtree>();
            System.Guid guid1 = System.Guid.NewGuid();
            addedList.Add(new Subtree(astList, guid1));
            GraphSyncData syncData = new GraphSyncData(null, addedList, null);

            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);

            astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            astList.Add(assign);
            List<Subtree> deletedList = new List<Subtree>();
            deletedList.Add(new Subtree(astList, guid1));

            syncData = new GraphSyncData(deletedList, null, null);
            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue(mirror.GetData().IsNull);
        }

        [Test]
        public void GraphILTest_Assign02()
        {
            ////////////////////////////////////////////////////////////////////
            // Adds a node => a = 10 + 20;
            // Creates Subtree and sync data and executes it via delta execution
            ////////////////////////////////////////////////////////////////////

            // Build the AST tree
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                    new ProtoCore.AST.AssociativeAST.IntNode(10),
                    new ProtoCore.AST.AssociativeAST.IntNode(20),
                    ProtoCore.DSASM.Operator.add),
                ProtoCore.DSASM.Operator.assign);
            List<ProtoCore.AST.AssociativeAST.AssociativeNode> astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            astList.Add(assign);

            // Instantiate GraphSyncData
            List<Subtree> addedList = new List<Subtree>();
            addedList.Add(new Subtree(astList, System.Guid.NewGuid()));
            GraphSyncData syncData = new GraphSyncData(null, addedList, null);

            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 30);
        }

        [Test]
        public void GraphILTest_Assign02_AstInput()
        {
            ////////////////////////////////////////////////////////////////////
            // Adds a node => a = 10 + 20;
            // Creates Subtree and sync data and executes it via delta execution
            ////////////////////////////////////////////////////////////////////

            // Build the AST tree
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                    new ProtoCore.AST.AssociativeAST.IntNode(10),
                    new ProtoCore.AST.AssociativeAST.IntNode(20),
                    ProtoCore.DSASM.Operator.add),
                ProtoCore.DSASM.Operator.assign);

            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(assign);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 30);
        }

        [Test]
        public void GraphILTest_Assign03_astInput()
        {
            ////////////////////////////////////////////////////////////////////
            // Adds nodes => a = 10; c = 20; b = a + c;
            // Creates 3 separate Subtrees 
            ////////////////////////////////////////////////////////////////////

            List<ProtoCore.AST.AssociativeAST.AssociativeNode> astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();

            // Build the AST trees
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign1 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.IntNode(10),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign1);

            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign2 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("c"),
                new ProtoCore.AST.AssociativeAST.IntNode(20),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign2);

            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign3 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("b"),
                new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                    new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                    new ProtoCore.AST.AssociativeAST.IdentifierNode("c"),
                    ProtoCore.DSASM.Operator.add),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign3);

            // update graph with ast input
            CodeBlockNode cNode = new CodeBlockNode();
            cNode.Body = astList;
            liveRunner.UpdateGraph(cNode);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("b");
            Assert.IsTrue((Int64)mirror.GetData().Data == 30);
        }

        [Test]
        public void GraphILTest_Assign04_astInput()
        {
            ////////////////////////////////////////////////////////////////////
            // Adds nodes => a = 10; 
            // executes it
            // Adds node => c = 20;
            // executes it
            // Adds node => b = a + c;
            // executes it
            ////////////////////////////////////////////////////////////////////

            // Build the AST trees
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign1 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.IntNode(10),
                ProtoCore.DSASM.Operator.assign);

            // update graph
            liveRunner.UpdateGraph(assign1);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);

            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign2 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("c"),
                new ProtoCore.AST.AssociativeAST.IntNode(20),
                ProtoCore.DSASM.Operator.assign);

            // update graph
            liveRunner.UpdateGraph(assign2);

            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
            mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((Int64)mirror.GetData().Data == 20);

            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign3 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("b"),
                new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                    new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                    new ProtoCore.AST.AssociativeAST.IdentifierNode("c"),
                    ProtoCore.DSASM.Operator.add),
                ProtoCore.DSASM.Operator.assign);

            // update graph
            liveRunner.UpdateGraph(assign3);

            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
            mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((Int64)mirror.GetData().Data == 20);
            mirror = liveRunner.InspectNodeValue("b");
            Assert.IsTrue((Int64)mirror.GetData().Data == 30);
        }

        [Test]
        public void GraphILTest_Assign05()
        {
            ////////////////////////////////////////////////////////////////////
            // Adds nodes => a = 10; 
            // executes it
            // Adds node => c = 20;
            // executes it
            // Adds node => b = a + c;
            // executes it
            // deletes node => c = 20;
            // executes updated graph
            ////////////////////////////////////////////////////////////////////

            List<ProtoCore.AST.AssociativeAST.AssociativeNode> astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();

            // Build the AST trees
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign1 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.IntNode(10),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign1);
            List<Subtree> addedList = new List<Subtree>();
            addedList.Add(new Subtree(astList, System.Guid.NewGuid()));

            // Instantiate GraphSyncData
            GraphSyncData syncData = new GraphSyncData(null, addedList, null);
            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);

            //string o = liveRunner.GetCoreDump();

            astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign2 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("c"),
                new ProtoCore.AST.AssociativeAST.IntNode(20),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign2);
            addedList = new List<Subtree>();
            System.Guid guid1 = System.Guid.NewGuid();
            addedList.Add(new Subtree(astList, guid1));

            syncData = new GraphSyncData(null, addedList, null);
            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
            mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((Int64)mirror.GetData().Data == 20);

            //string o = liveRunner.GetCoreDump();

            astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign3 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("b"),
                new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                    new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                    new ProtoCore.AST.AssociativeAST.IdentifierNode("c"),
                    ProtoCore.DSASM.Operator.add),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign3);
            addedList = new List<Subtree>();
            addedList.Add(new Subtree(astList, System.Guid.NewGuid()));

            syncData = new GraphSyncData(null, addedList, null);
            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
            mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((Int64)mirror.GetData().Data == 20);
            mirror = liveRunner.InspectNodeValue("b");
            Assert.IsTrue((Int64)mirror.GetData().Data == 30);

            //o = liveRunner.GetCoreDump();

            astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            astList.Add(assign2);
            List<Subtree> deletedList = new List<Subtree>();
            deletedList.Add(new Subtree(astList, guid1));

            syncData = new GraphSyncData(deletedList, null, null);
            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
            mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue(mirror.GetData().IsNull);
            mirror = liveRunner.InspectNodeValue("b");
            Assert.IsTrue(mirror.GetData().IsNull);

            //o = liveRunner.GetCoreDump();
        }

        [Test]
        public void GraphILTest_ModifiedNode01()
        {
            ////////////////////////////////////////////////////////////////////
            // Adds nodes => c = 78; d = a;
            // Create subtree, execute
            // Adds nodes => a = 10; 
            // Adds node => b = a;
            // Create subtree, execute
            // Modify subtree => a = b;
            // execute updated graph (cylcic dependency should not occur)
            ////////////////////////////////////////////////////////////////////

            List<ProtoCore.AST.AssociativeAST.AssociativeNode> astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();

            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign0 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("c"),
                new ProtoCore.AST.AssociativeAST.IntNode(78),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign0);

            assign0 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("d"),
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign0);

            List<Subtree> addedList = new List<Subtree>();
            System.Guid guid0 = System.Guid.NewGuid();
            addedList.Add(new Subtree(astList, guid0));

            GraphSyncData syncData = new GraphSyncData(null, addedList, null);
            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((Int64)mirror.GetData().Data == 78);

            mirror = liveRunner.InspectNodeValue("d");
            Assert.IsTrue(mirror.GetData().IsNull);

            // Build the AST trees
            astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign1 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.IntNode(10),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign1);

            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign2 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("b"),
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign2);
            addedList = new List<Subtree>();
            System.Guid guid1 = System.Guid.NewGuid();
            addedList.Add(new Subtree(astList, guid1));

            syncData = new GraphSyncData(null, addedList, null);
            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
            mirror = liveRunner.InspectNodeValue("b");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
            mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((Int64)mirror.GetData().Data == 78);
            mirror = liveRunner.InspectNodeValue("d");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);

            astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign3 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.IdentifierNode("b"),
                ProtoCore.DSASM.Operator.assign);

            astList.Add(assign3);
            List<Subtree> modifiedList = new List<Subtree>();
            modifiedList.Add(new Subtree(astList, guid1));

            syncData = new GraphSyncData(null, null, modifiedList);
            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);

            mirror = liveRunner.InspectNodeValue("b");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);

            mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((Int64)mirror.GetData().Data == 78);

            mirror = liveRunner.InspectNodeValue("d");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
        }

        [Test]
        public void TestDeltaExpression_01()
        {
            // emit the DS code from the AST tree
            UpdateDsInterpreter("a=10;");

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);

            //string o = liveRunner.GetCoreDump();

            // emit the DS code from the AST tree
            UpdateDsInterpreter("c=20;");

            mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((Int64)mirror.GetData().Data == 20);
            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);

            //string o = liveRunner.GetCoreDump();

            // emit the DS code from the AST tree
            UpdateDsInterpreter("b = a+c;");

            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
            mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((Int64)mirror.GetData().Data == 20);
            mirror = liveRunner.InspectNodeValue("b");
            Assert.IsTrue((Int64)mirror.GetData().Data == 30);

            //o = liveRunner.GetCoreDump();

            // emit the DS code from the AST tree
            UpdateDsInterpreter("c= 30;");

            mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);
            mirror = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((Int64)mirror.GetData().Data == 30);
            mirror = liveRunner.InspectNodeValue("b");
            Assert.IsTrue((Int64)mirror.GetData().Data == 40);

            //o = liveRunner.GetCoreDump();
        }

        [Test]
        public void TestDeltaExpression_02()
        {
            // emit the DS code from the AST tree
            UpdateDsInterpreter("x=99;");

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("x");
            Assert.IsTrue((Int64)mirror.GetData().Data == 99);

            //string o = liveRunner.GetCoreDump();

            // emit the DS code from the AST tree
            UpdateDsInterpreter("y=x;");

            mirror = liveRunner.InspectNodeValue("y");
            Assert.IsTrue((Int64)mirror.GetData().Data == 99);
            mirror = liveRunner.InspectNodeValue("x");
            Assert.IsTrue((Int64)mirror.GetData().Data == 99);

            // emit the DS code from the AST tree
            UpdateDsInterpreter("x = 100;");

            mirror = liveRunner.InspectNodeValue("x");
            Assert.IsTrue((Int64)mirror.GetData().Data == 100);
            mirror = liveRunner.InspectNodeValue("y");
            Assert.IsTrue((Int64)mirror.GetData().Data == 100);
        }

        [Test]
        [Category("PortToCodeBlocks")]
        public void TestDeltaExpressionFFI_01()
        {
            UpdateDsInterpreter(@"import (""FFITarget.dll"");");
            UpdateDsInterpreter("p = DummyPoint.ByCoordinates(10,10,10);");

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("p");

            //==============================================
            // Translate the point
            // newPoint = p.Translate(1,2,3);
            //==============================================

            UpdateDsInterpreter("newPoint = p.Translate(1,2,3);");
            mirror = liveRunner.InspectNodeValue("newPoint");

            //==============================================
            // Build a binary expression to retirieve the x property
            // xval = newPoint.X
            //==============================================
            UpdateDsInterpreter("xval = newPoint.X;");
            mirror = liveRunner.InspectNodeValue("xval");

            //==============================================
            //
            // p = Point.Bycoordinates(10.0, 10.0, 10.0);
            // newPoint = p.Translate(1.0,2.0,3.0);
            // xval = newPoint.X;
            //
            //==============================================
            Assert.IsTrue((double)mirror.GetData().Data == 11.0);

        }

        [Test]
        [Category("PortToCodeBlocks")]
        public void TestDeltaExpressionFFI_02()
        {
            UpdateDsInterpreter(@"import (""FFITarget.dll"");");
            UpdateDsInterpreter("p = DummyPoint.ByCoordinates(10,10,10);");

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("p");

            //==============================================
            // Build a binary expression to retirieve the x property
            // xval = newPoint.X
            //==============================================
            UpdateDsInterpreter("xval = p.X;");
            mirror = liveRunner.InspectNodeValue("xval");

            //==============================================
            //
            // p = Point.Bycoordinates(10.0, 10.0, 10.0);
            // newPoint = p.Translate(1.0,2.0,3.0);
            // xval = newPoint.X;
            //
            //==============================================
            Assert.IsTrue((double)mirror.GetData().Data == 10.0);

            //==============================================
            // Translate the point
            // newPoint = p.Translate(1,2,3);
            //==============================================

            UpdateDsInterpreter("p = p.Translate(1,2,3);");

            mirror = liveRunner.InspectNodeValue("p");

            mirror = liveRunner.InspectNodeValue("xval");

            //==============================================
            //
            // p = Point.Bycoordinates(10.0, 10.0, 10.0);
            // newPoint = p.Translate(1.0,2.0,3.0);
            // xval = newPoint.X;
            //
            //==============================================
            Assert.IsTrue((double)mirror.GetData().Data == 11.0);

        }

        [Test]
        public void GraphILTest_ComplexWatch01()
        {
            // Build the AST trees
            // x = 1..10;
            ProtoCore.AST.AssociativeAST.RangeExprNode rangeExpr = new ProtoCore.AST.AssociativeAST.RangeExprNode();
            rangeExpr.From = new ProtoCore.AST.AssociativeAST.IntNode(0);
            rangeExpr.To = new ProtoCore.AST.AssociativeAST.IntNode(5);
            rangeExpr.Step = new ProtoCore.AST.AssociativeAST.IntNode(1);
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                rangeExpr,
                ProtoCore.DSASM.Operator.assign);
            List<ProtoCore.AST.AssociativeAST.AssociativeNode> astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            astList.Add(assign);

            // Instantiate GraphSyncData
            List<Subtree> addedList = new List<Subtree>();
            addedList.Add(new Subtree(astList, System.Guid.NewGuid()));
            GraphSyncData syncData = new GraphSyncData(null, addedList, null);

            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            var collection = mirror.GetData().GetElements().ToList();
            Assert.IsTrue((Int64)collection[1].Data == 1);
        }


        [Test]
        public void GraphILTest_DeletedNode01()
        {
            //====================================
            // Create a = 10 
            // Execute and verify a = 10
            // Delete a = 10
            // Create b = a
            // Execute and verify b = null
            //====================================

            // Create a = 10 
            // Execute and verify a = 10
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                new ProtoCore.AST.AssociativeAST.IntNode(10),
                ProtoCore.DSASM.Operator.assign);
            List<ProtoCore.AST.AssociativeAST.AssociativeNode> astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            astList.Add(assign);

            Guid guid = System.Guid.NewGuid();

            // Instantiate GraphSyncData
            List<Subtree> addedList = new List<Subtree>();
            addedList.Add(new Subtree(astList, guid));
            GraphSyncData syncData = new GraphSyncData(null, addedList, null);

            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            Assert.IsTrue((Int64)mirror.GetData().Data == 10);




            // Delete a = 10
            List<Subtree> deletedList = new List<Subtree>();
            deletedList.Add(new Subtree(null, guid));
            syncData = new GraphSyncData(deletedList, null, null);
            liveRunner.UpdateGraph(syncData);



            // Create b = a 
            // Execute and verify b = null
            ProtoCore.AST.AssociativeAST.BinaryExpressionNode assign2 = new ProtoCore.AST.AssociativeAST.BinaryExpressionNode(
                new ProtoCore.AST.AssociativeAST.IdentifierNode("b"),
                new ProtoCore.AST.AssociativeAST.IdentifierNode("a"),
                ProtoCore.DSASM.Operator.assign);
            astList = new List<ProtoCore.AST.AssociativeAST.AssociativeNode>();
            astList.Add(assign2);

            guid = System.Guid.NewGuid();

            // Instantiate GraphSyncData
            addedList = new List<Subtree>();
            addedList.Add(new Subtree(astList, guid));
            syncData = new GraphSyncData(null, addedList, null);

            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            mirror = liveRunner.InspectNodeValue("b");
            Assert.IsTrue(mirror.GetData().IsNull);

        }

        [Test]
        public void GraphILTest_DeletedBinaryExpresionDoesNotEffectReferences()
        {
            //====================================
            // Create a = true; 
            // b = true;
            // c = a & b;
            // d = a & b;
            // Execute and verify a = true
            // b= true
            // c = true
            // d = true
            // Delete c = a&b
            // 
            // Execute and verify d = true;
            //====================================

            // Create a = true; 
            // b = true;
            // c = a & b;
            // d = a & b;
            BinaryExpressionNode assign1 = new BinaryExpressionNode(
                new IdentifierNode("a"),
                new BooleanNode(true),
            Operator.assign);

            BinaryExpressionNode assign2 = new BinaryExpressionNode(
                new IdentifierNode("b"),
                new BooleanNode(true),
            Operator.assign);

            BinaryExpressionNode assign3 = new BinaryExpressionNode(
                new IdentifierNode("c"),
                new BinaryExpressionNode(new IdentifierNode("a"), new IdentifierNode("b")
                    , Operator.and)
            ,Operator.assign);

            BinaryExpressionNode assign4 = new BinaryExpressionNode(
                new IdentifierNode("d"),
                     new BinaryExpressionNode(new IdentifierNode("a"), new IdentifierNode("b")
                    , Operator.and)
            ,Operator.assign);

            List<AssociativeNode> astList = new List<AssociativeNode>() {assign1,assign2,assign3,assign4};



            Guid guid = System.Guid.NewGuid();


            // Instantiate GraphSyncData
            List<Subtree> addedList = new List<Subtree>();
            addedList.Add(new Subtree(astList,guid));

            GraphSyncData syncData = new GraphSyncData(null, addedList, null);

            // emit the DS code from the AST tree
            liveRunner.UpdateGraph(syncData);

            // Execute and verify c = true
            // Execute and verify d = true
            RuntimeMirror mirrorc = liveRunner.InspectNodeValue("c");
            Assert.IsTrue((bool)mirrorc.GetData().Data == true);
            RuntimeMirror mirrord = liveRunner.InspectNodeValue("d");
            Assert.IsTrue((bool)mirrord.GetData().Data == true);



            // Delete c = a&b
            var deleteGuid = Guid.NewGuid();
            var deletedsb = new Subtree(new List<AssociativeNode> { assign3 }, deleteGuid);
            List<Subtree> deletedList = new List<Subtree>();
            deletedList.Add(deletedsb);
            syncData = new GraphSyncData(deletedList, null, null);
            liveRunner.UpdateGraph(syncData);

            // Execute and verify c = true
            // Execute and verify d = true
            RuntimeMirror mirrorc2 = liveRunner.InspectNodeValue("c");
            Assert.IsTrue(mirrorc2.GetData().Data == null);
            RuntimeMirror mirrord2 = liveRunner.InspectNodeValue("d");
            Assert.IsTrue((bool)mirrord2.GetData().Data == true);


        }

        private void AssertValue(string varname, object value)
        {
            var mirror = liveRunner.InspectNodeValue(varname);
            MirrorData data = mirror.GetData();
            object svValue = data.Data;
            if (value is double)
            {
                Assert.AreEqual((double)svValue, Convert.ToDouble(value));
            }
            else if (value is int)
            {
                Assert.AreEqual((Int64)svValue, Convert.ToInt64(value));
            }
            else if (value is bool)
            {
                Assert.AreEqual((bool)svValue, Convert.ToBoolean(value));
            }
            else if (value is IEnumerable<int>)
            {
                Assert.IsTrue(data.IsCollection);
                var values = (value as IEnumerable<int>).ToList().Select(v => (object)v).ToList();
                TestFrameWork.AssertValue(data, values);
            }
            else if (value is IEnumerable<double>)
            {
                Assert.IsTrue(data.IsCollection);
                var values = (value as IEnumerable<double>).ToList().Select(v => (object)v).ToList();
                TestFrameWork.AssertValue(data, values);
            }
        }

        [Test]
        [Category("PortToCodeBlocks")]
        public void TestAdd01()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",
                "x = a; y = a; z = a; p = DummyPoint.ByCoordinates(x, y, z); px = p.X;",
            };
            List<Guid> guids = Enumerable.Range(0, codes.Count).Select(_ => System.Guid.NewGuid()).ToList();
            IEnumerable<int> index = Enumerable.Range(0, codes.Count);

            int shuffleCount = codes.Count;

            // in which add order, LiveRunner should get the same result.
            for (int i = 0; i < shuffleCount; ++i)
            {
                liveRunner.ResetVMAndResyncGraph(new List<string> { "FFITarget.dll" });

                index = index.OrderBy(_ => randomGen.Next());
                var added = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("px");
                var value = (double)mirror.GetData().Data;
                Assert.AreEqual(value, 1);
            }
        }


        [Test]
        [Category("PortToCodeBlocks")]
        public void TestModify01()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",
                "x = a; y = a; z = a; p = DummyPoint.ByCoordinates(x, y, z); px = p.X;",
            };
            List<Guid> guids = Enumerable.Range(0, codes.Count).Select(_ => System.Guid.NewGuid()).ToList();

            // add two nodes
            IEnumerable<int> index = Enumerable.Range(0, codes.Count);
            var added = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("px");
            var value = (double)mirror.GetData().Data;
            Assert.AreEqual(value, 1);

            for (int i = 0; i < 10; ++i)
            {
                codes[0] = "a = " + i.ToString() + ";";
                var modified = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

                syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                mirror = liveRunner.InspectNodeValue("px");
                value = (double)mirror.GetData().Data;
                Assert.AreEqual(value, i);
            }
        }

        [Test]
        public void TestModifyReplicationGuide01()
        {
            List<string> codes = new List<string>() 
            {
@"import(""DesignScriptBuiltin.dll"");
a = (1..2) + (1..2); i = a[0];
",

@"
a = (1..2)<1> + (1..2)<2>; i = a[0][0];
"
            };

            Guid guid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("i", 2);

            // Modify function def - removed imperative block
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("i", 2);
        }

        [Test]
        public void RegressMAGN747()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",
            };
            Guid guid = System.Guid.NewGuid();

            // add two nodes
            IEnumerable<int> index = Enumerable.Range(0, codes.Count);
            var added = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[idx])).ToList();

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("a");
            var value = (Int64)mirror.GetData().Data;
            Assert.AreEqual(value, 1);

            // Simulate delete a = 1 and add CBN a = 2
            int newval = 2;
            codes[0] = "a = " + newval.ToString() + ";";
            var modified = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[idx])).ToList();

            List<Subtree> deletedList = new List<Subtree>();
            deletedList.Add(new Subtree(null, guid));

            syncData = new GraphSyncData(deletedList, null, modified);
            liveRunner.UpdateGraph(syncData);

            Console.WriteLine("a = " + liveRunner.InspectNodeValue("a").GetStringData());
            AssertValue("a", newval);

        }

        [Test]
        public void RegressMAGN750()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",
                "b = a; c = b + 1;",
            };
            List<Guid> guids = Enumerable.Range(0, codes.Count).Select(_ => System.Guid.NewGuid()).ToList();

            // add two nodes
            IEnumerable<int> index = Enumerable.Range(0, codes.Count);
            var added = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("c");
            var value = (Int64)mirror.GetData().Data;
            Assert.AreEqual(value, 2);

            for (int i = 0; i < 10; ++i)
            {
                codes[0] = "a = " + i.ToString() + ";";
                var modified = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

                syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                Console.WriteLine("c = " + liveRunner.InspectNodeValue("c").GetStringData());
                AssertValue("c", i + 1);
            }
        }



        [Test]
        public void RegressMAGN750_1()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",
                "b = a; c = b + 1;",
            };
            List<Guid> guids = Enumerable.Range(0, codes.Count).Select(_ => System.Guid.NewGuid()).ToList();

            // add two nodes
            IEnumerable<int> index = Enumerable.Range(0, codes.Count);
            var added = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("c");
            var value = (Int64)mirror.GetData().Data;
            Assert.AreEqual(value, 2);

            int newval = 2;
            codes[0] = "a = " + newval.ToString() + ";";
            var modified = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            Console.WriteLine("c = " + liveRunner.InspectNodeValue("c").GetStringData());
            AssertValue("c", newval + 1);

        }

        [Test]
        [Category("PortToCodeBlocks")]
        public void RegressMAGN753()
        {
            List<string> codes = new List<string>() 
            {
                "t = 1..2;",
                "x = t; a = x;",
                "z = a; pts = DummyPoint.ByCoordinates(z, 10, 2); ptsx = pts.X;"
            };
            List<Guid> guids = Enumerable.Range(0, codes.Count).Select(_ => System.Guid.NewGuid()).ToList();

            // add two nodes
            IEnumerable<int> index = Enumerable.Range(0, codes.Count);
            var added = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            for (int i = 1; i <= 10; ++i)
            {
                codes[0] = "t = 0.." + i.ToString() + ";";
                var modified = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

                syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                Console.WriteLine("a = " + liveRunner.InspectNodeValue("a").GetStringData());
                AssertValue("a", Enumerable.Range(0, i + 1));

                Console.WriteLine("ptsx = " + liveRunner.InspectNodeValue("ptsx").GetStringData());
                AssertValue("ptsx", Enumerable.Range(0, i + 1));

                Console.WriteLine("pts = " + liveRunner.InspectNodeValue("pts").GetStringData());
                Assert.IsTrue(!string.IsNullOrEmpty(liveRunner.InspectNodeValue("pts").GetStringData()));
            }
        }

        [Test]
        public void RegressMAGN765()
        {
            List<string> codes = new List<string>() 
            {
                "a=10;b=20;c=30;",
                "var1=DummyPoint.ByCoordinates(a,b,c);",
                "var2=DummyPoint.ByCoordinates(a,a,c);"
            };
            List<Guid> guids = Enumerable.Range(0, codes.Count).Select(_ => System.Guid.NewGuid()).ToList();

            // add two nodes
            IEnumerable<int> index = Enumerable.Range(0, codes.Count);
            var added = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            for (int i = 1; i <= 10; ++i)
            {
                codes[0] = "a=10;b=20;c=" + i.ToString() + ";";
                var modified = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

                syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                var var1_value = liveRunner.InspectNodeValue("var1").GetStringData();
                Console.WriteLine("var1 = " + var1_value);
                Assert.IsTrue(!string.IsNullOrEmpty(var1_value));

                var var2_value = liveRunner.InspectNodeValue("var2").GetStringData();
                Console.WriteLine("var2 = " + var2_value);
                Assert.IsTrue(!string.IsNullOrEmpty(var2_value));
            }
        }

        [Test]
        public void RegressMAGN773()
        {
            List<string> codes = new List<string>() 
            {
                "h=1;",
                "k=h;ll=k+2;",
                "v=ll;hf=v+2;",
                "a45=hf;vv=DummyPoint.ByCoordinates(a45, 3, 1);"
            };
            List<Guid> guids = Enumerable.Range(0, codes.Count).Select(_ => System.Guid.NewGuid()).ToList();

            // add two nodes
            IEnumerable<int> index = Enumerable.Range(0, codes.Count);
            var added = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            for (int i = 1; i <= 10; ++i)
            {
                codes[0] = "h=1.." + i.ToString() + ";";

                index = Enumerable.Range(0, 2);
                var modified = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guids[idx], codes[idx])).ToList();

                syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                var strValue = liveRunner.InspectNodeValue("vv").GetStringData();
                Console.WriteLine("vv = " + strValue);
                Assert.IsTrue(!string.IsNullOrEmpty(strValue));

                strValue = liveRunner.InspectNodeValue("hf").GetStringData();
                Console.WriteLine("hf = " + strValue);
                Assert.IsTrue(!string.IsNullOrEmpty(strValue));
            }
        }

        [Test]
        public void TestFunctionDefinition01()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 1; } x = f();"
            };

            Guid guid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 1);
        }

        [Test]
        public void TestFunctionDefinitionWithLanguageblocks01()
        {
            List<string> codes = new List<string>() 
            {
                @"
                def f(x:int) 
                { 
                    return = [Imperative]
                    {
                        return = x + 1; 
                    }
                } 
                y = f(1);"
            };

            Guid guid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("y", 2);
        }

        [Test]
        public void TestFunctionDefinitionWithLanguageblocks02()
        {
            List<string> codes = new List<string>() 
            {
@"
def f() 
{
    return = [Imperative]
    {
        return = 1;
    }
}
",

@"
def f() 
{
    return = 2;
}
",

 @" p = f();"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("p", 1);

            // Modify function def - removed imperative block
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]));

           syncData = new GraphSyncData(null, null, modified);
           liveRunner.UpdateGraph(syncData);
           AssertValue("p", 2);
        }


        [Test]
        public void TestFunctionModification01()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { t = 41; return = t;} x = f();",
                "def f() { t1 = 41; t2 = 42; return = [t1, t2]; } x = f();",
                "def f() { t1 = 41; t2 = 42; t3 = 43; return = [t1, t2, t3];} x = f();"
            };

            Guid guid = System.Guid.NewGuid();

            {
                List<Subtree> added = new List<Subtree>();
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("x", 41);
            }

            {
                // Modify the function and verify
                List<Subtree> modified = new List<Subtree>();
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                AssertValue("x", new int[] { 41, 42 });
            }

            {
                // Modify the function and verify
                List<Subtree> modified = new List<Subtree>();
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[2]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                AssertValue("x", new int[] { 41, 42, 43 });
            }
        }

        [Test]
        public void TestFunctionModification02()
        {
            // Test function re-defintion but without parameters
            List<string> codes = new List<string>() 
            {
                "def f() { t = 41; return = t;} x = f(); r = __Equals(x, 41);",
                "def f() { t1 = 41; t2 = 42; return = [t1, t2]; } x = f(); r = __Equals(x, [41, 42]);",
                "def f() { t1 = 41; t2 = 42; t3 = 43; return = [t1, t2, t3];} x = f(); r = __Equals(x, [41, 42, 43]);",
                "def f() { t1 = 43; t2 = 42; t3 = 41; return = [t1, t2, t3];} x = f(); r = __Equals(x, [43, 42, 41]);",
                "def f() { t1 = t2 + t3; return = t;} x = f(); r = __Equals(x, null);",
                "def f() { t1 = 2; t2 = 5; t3 = t1..t2; return = t3;} x = f(); r = __Equals(x, [2, 3, 4, 5]);",
                "def f() { t1 = 2; t2 = 5; t3 = t1..t2..#2; return = t3;} x = f(); r = __Equals(x, [2, 5]);",
                "def f() { a = 1; b = 2; c = (a == b) ? 3 : 4; return = c; } x = f(); r = __Equals(x, 4);",
                "def f() { a = 2; b = 2; c = (a == b) ? 3 : 4; return = c; } x = f(); r = __Equals(x, 3);",
            };

            Guid guid = System.Guid.NewGuid();

            {
                List<Subtree> added = new List<Subtree>();
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("r", true);
            }

            IEnumerable<int> indexes = Enumerable.Range(0, codes.Count);
            int shuffleCount = codes.Count;

            for (int i = 0; i < shuffleCount; ++i)
            {
                indexes = indexes.OrderBy(_ => randomGen.Next());

                foreach (var index in indexes)
                {
                    List<Subtree> modified = new List<Subtree>();
                    modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[index]));

                    var syncData = new GraphSyncData(null, null, modified);
                    liveRunner.UpdateGraph(syncData);

                    AssertValue("r", true);
                }
            }
        }

        [Test]
        public void TestFunctionModification03()
        {
            // Test function re-defintion but without parameters
            List<string> codes = new List<string>() 
            {
                @"
def f() 
{ 
    t = 41; 
    return = t;
} 
x = f(); 
r = __Equals(x, 41);
",
                @"
def f() 
{ 
    t1 = 41; 
    t2 = 42; 
    return = [t1, t2]; 
} 
x = f(); 
r = __Equals(x, [41, 42]);
",
            };

            Guid guid = System.Guid.NewGuid();

            // Create CBN
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", true);

            // Modify CBN
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", true);
        }


        [Test]
        public void TestFunctionModification04()
        {
            // Tracked in: http://adsk-oss.myjetbrains.com/youtrack/issue/MAGN-4161
            // AST node to string is causing a crash

            // Test function re-define and should remove the old function
            List<string> codes = new List<string>() 
            {
                "def f() { return = 41; } x = f(); r1 = __Equals(x, 41); y = f(0); r2 = __Equals(y, null); r = r1 && r2;",
                "def f(x) { return = 42;} x = f(0); r1 = __Equals(x, 42); y = f(); r2 = __Equals(y, null); r = r1 && r2;",
            };

            Guid guid = System.Guid.NewGuid();

            {
                List<Subtree> added = new List<Subtree>();
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("r", true);
            }


            IEnumerable<int> indexes = Enumerable.Range(0, codes.Count);
            int shuffleCount = codes.Count;

            for (int i = 0; i < shuffleCount; ++i)
            {
                indexes = indexes.OrderBy(_ => randomGen.Next());

                foreach (var index in indexes)
                {
                    List<Subtree> modified = new List<Subtree>();
                    modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[index]));

                    var syncData = new GraphSyncData(null, null, modified);
                    liveRunner.UpdateGraph(syncData);

                    AssertValue("r", true);
                }
            }
        }

        [Test]
        public void TestSimpleFunctionRedefinition01()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 5;} x = f();",
                "def f() { return = 10; } x = f();"
            };

            Guid guid = System.Guid.NewGuid();

            {
                List<Subtree> added = new List<Subtree>();
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("x", 5);
            }

            {
                // Modify the function and verify
                List<Subtree> modified = new List<Subtree>();
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                AssertValue("x", 10);
            }
        }

        [Test]
        public void TestSimpleFunctionRedefinition02()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = null;}",
                "def f() { return = 10; }",
                "x = f();"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();

            {
                List<Subtree> added = new List<Subtree>();
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);
            }

            {
                // Modify the function 
                List<Subtree> modified = new List<Subtree>();
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);
            }


            {
                // Call the function
                List<Subtree> added = new List<Subtree>();
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);
                AssertValue("x", 10);
            }
        }

        [Test]
        public void TestSimpleFunctionRedefinition03()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = null;}",
                "def f() { return = 10; }",
                "x = f();",
                "def f() { return = 5; }",
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();

            {
                List<Subtree> added = new List<Subtree>();
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);
            }

            {
                // Modify the function 
                List<Subtree> modified = new List<Subtree>();
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);
            }


            {
                // Call the function
                List<Subtree> added = new List<Subtree>();
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);
                AssertValue("x", 10);
            }

            {
                // Modify the function 
                List<Subtree> modified = new List<Subtree>();
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[3]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);
                AssertValue("x", 5);
            }
        }

        [Test]
        public void TestSimpleFunctionRedefinition04()
        {
            List<string> codes = new List<string>() 
            {                    
                "def f(){y = 1; return = 2;} x = f();",
                "def f(){return = 1;} x = f();"
            };

            Guid guid = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();

            // Create CBNs
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 2);

            // Modify CBN2 - remove the last line
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 1);
        }

        [Test]
        public void TestSimpleFunctionRedefinition05()
        {
            List<string> codes = new List<string>() 
            {                    
                "def f(x){return = x + 2;} p = f(10);",
                "def f(x){return = x - 2;} p = f(10);",
            };

            Guid guid = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();

            // Create CBN
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("p", 12);

            // Modify function in CBN
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("p", 8);
        }

        [Test]
        public void TestFunctionRedefinitionOnNewNode01()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 5;} x = f();",
                "def f() { return = 10; } y = f();"
            };

            Guid guid = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();

            {
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("x", 5);
            }

            // Simualate creating a new CBN for a function definition
            // This should still yield the same result as the codegen will not add the new function.
            // This error will have been handled at the front-end (UI)
            guid = System.Guid.NewGuid();
            {
                added = new List<Subtree>();
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("y", 5);
            }
        }


        [Test]
        public void TestFunctionRedefinitionOnExistingNode01()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 5;}",
                "x = f();",
                "def f() { return = 10; }"
            };

            // Create 2 CBNs 

            List<Subtree> added = new List<Subtree>();


            // A CBN with function def f
            Guid guid_func = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[0]));

            // A new CBN that uses function f
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 5);


            // Redefine the CBN
            List<Subtree> modified = new List<Subtree>();

            // Mark the CBN that uses f as modified
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[2]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that x must have automatically re-executed
            AssertValue("x", 10);

        }

        [Test]
        public void TestFunctionRedefinitionOnUnmodifiedNode01()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 5;}",
                "x = f();",
                "def f() { return = 10; }"
            };

            // Create 2 CBNs 

            List<Subtree> added = new List<Subtree>();


            // A CBN with function def f
            Guid guid_func = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[0]));

            // A new CBN that uses function f
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 5);


            // Redefine the CBN
            List<Subtree> modified = new List<Subtree>();

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[2]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that x must have automatically re-executed
            AssertValue("x", 10);

        }

        [Test]
        public void TestFunctionRedefinitionOnUnmodifiedNode02()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 5;}",
                "x = f();",
                "y = f();",
                "def f() { return = 10; }"
            };

            // Create 2 CBNs 
            List<Subtree> added = new List<Subtree>();


            // A CBN with function def f
            Guid guid_func = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[0]));

            // A new CBN that calls function f
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            // Create another CBN that calls function d
            guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[2]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 5);


            // Redefine the CBN
            List<Subtree> modified = new List<Subtree>();

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[3]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that x must have automatically re-executed
            AssertValue("x", 10);
            AssertValue("y", 10);

        }

        [Test]
        public void TestFunctionRedefinitionWithLanguageblocks01()
        {
            List<string> codes = new List<string>() 
            {
                @"
                def f(x:int) 
                { 
                    return = [Imperative]
                    {
                        return = x + 1; 
                    }
                }",
 
                @"y = f(1);",

                @"def f(x:int) 
                { 
                    return = [Imperative]
                    {
                        return = x + 10; 
                    }
                }"
            };

            // Create 2 CBNs 
            List<Subtree> added = new List<Subtree>();


            // A CBN with function def f
            Guid guid_func = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[0]));

            // A new CBN that calls function f
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Verify
            AssertValue("y", 2);

            // Redefine the function
            List<Subtree> modified = new List<Subtree>();

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[2]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that x must have automatically re-executed
            AssertValue("y", 11);

        }

        [Test]
        public void TestFunctionRedefinitionWithLanguageblocks02()
        {
            List<string> codes = new List<string>() 
            {
                @"
                def f(x:int) 
                { 
                    return = x + 1; 
                }",
 
                @"y = f(1);",

                @"def f(x:int) 
                { 
                    return = [Imperative]
                    {
                        return = x + 10; 
                    }
                }"
            };

            // Create 2 CBNs 
            List<Subtree> added = new List<Subtree>();


            // A CBN with function def f
            Guid guid_func = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[0]));

            // A new CBN that calls function f
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Verify
            AssertValue("y", 2);

            // Redefine the function
            List<Subtree> modified = new List<Subtree>();

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[2]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that x must have automatically re-executed
            AssertValue("y", 11);

        }

        [Test]
        public void TestFunctionOverloadRedefinitionOnUnmodifiedNode01()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 1;}",
                "def f(i : int) { return = i + 10;}",
                "x = f();",
                "y = f(2);",
                "def f(i : int) { return = i + 100; }"  // redefine the overload, it should only re-execute the overload call f(2)
            };

            List<Subtree> added = new List<Subtree>();

            // A CBN with function def f
            Guid guid_func1 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func1, codes[0]));


            // A CBN with function overload def f(i)
            Guid guid_func2 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func2, codes[1]));

            // CBN for calling function f
            var guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[2]));


            // CBN for calling overload function f(i)
            guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[3]));


            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 1);
            AssertValue("y", 12);


            // Redefine the CBN
            List<Subtree> modified = new List<Subtree>();

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func2, codes[4]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that the call to the function f has not re-executed
            AssertValue("x", 1);

            // Verify that the call to the overload function f(i) has re-executed
            AssertValue("y", 102);

        }

        [Test]
        public void TestFunctionOverloadRedefinitionOnUnmodifiedNode02()
        {
            // Tracked in: http://adsk-oss.myjetbrains.com/youtrack/issue/MAGN-4229
            List<string> codes = new List<string>() 
            {
                "def f() { return = 1;}",
                "def f(i : int) { return = i + 10;}",
                "x = f();",
                "y = f(2);",
                "def f() { return = 10; }",
                "def f(i : int) { return = i + 100; }"
            };

            List<Subtree> added = new List<Subtree>();


            // A CBN with function def f
            Guid guid_func1 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func1, codes[0]));


            // A CBN with function overload def f(i)
            Guid guid_func2 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func2, codes[1]));

            // CBN for calling function f
            var guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[2]));


            // CBN for calling overload function f(i)
            guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[3]));


            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 1);
            AssertValue("y", 12);


            // Redefine both functions
            List<Subtree> modified = new List<Subtree>();

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func1, codes[4]));
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func2, codes[5]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that the call to the function f has not re-executed
            AssertValue("x", 10);

            // Verify that the call to the overload function f(i) has re-executed
            AssertValue("y", 102);

        }

        [Test]
        [Category("Failure")]
        public void TestFunctionOverloadRedefinitionOnUnmodifiedNode03()
        {
            // Tracked in: http://adsk-oss.myjetbrains.com/youtrack/issue/MAGN-5370
            List<string> codes = new List<string>() 
            {
                "def foo(i:int) { return = i;}",
                "def bar : double(x:int) { return = x;}",
                "r = foo(bar(2));",
                "def foo(d:double) { return = d;}"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();
            Guid guid4 = System.Guid.NewGuid();

            // Create function foo, bar and a statement that uses them
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", 2);


            // Add overload foo
            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[3]));
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", 2.0);

        }


        public void TestFunctionOverloadOnNewNode01()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 5;} x = f();",
                "def f(i : int) { return = i + 1; } y = f(5);"
            };

            Guid guid = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();

            {
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("x", 5);
            }

            // Simualate creating a new CBN for a function definition
            // This should still yield the same result as the codegen will not add the new function.
            // This error will have been handled at the front-end (UI)
            guid = System.Guid.NewGuid();
            {
                added = new List<Subtree>();
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("y", 6);
            }
        }

        [Test]
        public void TestFunctionRedefinitionOfArguments01()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 1;}",
                "x = f();",
                "def f(a : int) { return = 1; }"
            };

            // Create 2 CBNs 
            List<Subtree> added = new List<Subtree>();


            // A CBN with function def f
            Guid guid_func = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[0]));

            // A new CBN that uses function f
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 1);


            // Redefine the CBN
            List<Subtree> modified = new List<Subtree>();

            // Mark the CBN that uses f as modified
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[2]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that x must have automatically re-executed and that it can no loger find the function
            RuntimeMirror mirror = liveRunner.InspectNodeValue("x");
            Assert.IsTrue(mirror.GetData().IsNull);

        }

        [Test]
        public void TestFunctionRedefinitionOfArguments02()
        {
            List<string> codes = new List<string>() 
            {
                "def f(a) { return = a;}",
                "x = f(1);",
                "def f(a, b) { return = a + b; }"
            };

            // Create 2 CBNs 
            List<Subtree> added = new List<Subtree>();


            // A CBN with function def f
            Guid guid_func = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[0]));

            // A new CBN that uses function f
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 1);


            // Redefine the CBN
            List<Subtree> modified = new List<Subtree>();

            // Mark the CBN that uses f as modified
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[2]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that x must have automatically re-executed and that it can no longer find the function 'f'
            RuntimeMirror mirror = liveRunner.InspectNodeValue("x");
            Assert.IsTrue(mirror.GetData().IsNull);

        }

        [Test]
        public void TestRedefineFunctionName01()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 1;}",
                "x = f();",
                "def g() { return = 1;}",
            };

            // Create 2 CBNs 
            List<Subtree> added = new List<Subtree>();


            // A CBN with function def f
            Guid guid_func = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[0]));

            // A new CBN that uses function f
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 1);


            // Redefine the CBN
            List<Subtree> modified = new List<Subtree>();

            // Mark the CBN that uses f as modified
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[2]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that x must have automatically re-executed and that it can no longer find the function 'f'
            RuntimeMirror mirror = liveRunner.InspectNodeValue("x");
            Assert.IsTrue(mirror.GetData().IsNull);

        }

        [Test]
        public void TestRedefineFunctionName02()
        {
            List<string> codes = new List<string>() 
            {
                "def f() { return = 1;} def f(i:int) { return = i;}",
                "x = f();y = f(2);",
                "def g() { return = 1;} def f(i:int) { return = i;}",
            };

            // Create 2 CBNs 
            List<Subtree> added = new List<Subtree>();


            // A CBN with function def f
            Guid guid_func = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[0]));

            // A new CBN that uses function f
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 1);
            AssertValue("y", 2);

            // Redefine the CBN
            List<Subtree> modified = new List<Subtree>();

            // Mark the CBN that uses f as modified
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid_func, codes[2]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Verify that x must have automatically re-executed and that it can no longer find the function 'f'
            RuntimeMirror mirror = liveRunner.InspectNodeValue("x");
            Assert.IsTrue(mirror.GetData().IsNull);

            // Verify that 'y' was not affected and retains its old value
            AssertValue("y", 2);

        }

        [Test]
        public void TestFunctionObjectInApply()
        {
            liveRunner.ResetVMAndResyncGraph(new List<string> { "DesignScriptBuiltin.dll", "FunctionObject.ds" });
            string code = @"
 def foo(x,y ) { return = x + y; }
 f = __CreateFunctionObject(foo, 2, [1], [null, 42], true); r = __Apply(f, 3);
 ";

            Guid guid = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            {
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, code));
                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);
                AssertValue("r", 45);
            }
        }

        [Test]
        public void TestCodeblockModification02()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",        // guid1
                "b = 2;",        // guid2
                "c = 3;",        // guid3
                "d = a + b;",    // guid4
                "d = a + c;",    // guid4
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();
            Guid guid4 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();

            // Create a, b, c CBNs
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));

            // Connect a and b to  d = a + b
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[3]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("d", 3);

            // Delete b
            List<Subtree> deleted = new List<Subtree>();
            deleted.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            syncData = new GraphSyncData(deleted, null, null);
            liveRunner.UpdateGraph(syncData);

            // Connect a and c to d = a + c
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[4]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("d", 4);
        }


        [Test]
        public void TestCodeblockModification03()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",
                "b = 2;",
                "c = a;",
                "c = b;",
                "d = c + 10;",
            };

            List<Subtree> added = new List<Subtree>();

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();
            Guid guid4 = System.Guid.NewGuid();

            // Create a and b
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));

            // Connect a to c 
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("c", 1);


            // Connect b to c 
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[3]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("c", 2);

            // Delete first node
            List<Subtree> deleted = new List<Subtree>();
            deleted.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            syncData = new GraphSyncData(deleted, null, null);
            liveRunner.UpdateGraph(syncData);


            // Add new node d = c + 10;
            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[4]));
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("d", 12);

        }

        [Test]
        public void TestCodeblockModification04()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",   // g1

                "y = a; x = y;",   // g2

                "c = a; b = c;",   // g3
                
                "y = b; x = y;",   // g2
                
            };

            List<Subtree> added = new List<Subtree>();

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();

            // Create 2 CBNs 
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("x", 1);


            // Create new CBN
            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));

            // Reconnect g2 
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[3]));

            syncData = new GraphSyncData(null, added, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("b", 1);


        }

        [Test]
        public void TestCodeblockModification05()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll""); p = DummyPoint.ByCoordinates(0.0, 0.0, 0.0); x = p.X;",
                "p = DummyPoint.ByCoordinates(0.0, 0.0, 0.0); a = p.X;",
                "p = DummyPoint.ByCoordinates(1.0, 0.0, 0.0); a = p.X;"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("x", 0.0);


            // Modify the 2nd statement to a = p.X 
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 0.0);

            // Modify the 1st statement to p = Point.ByCoordinates(1,0,0)
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1.0);
        }

        [Test]
        public void TestPersistentValuesOnUpdate()
        {
            // Tracked in: http://adsk-oss.myjetbrains.com/youtrack/issue/MAGN-3789

            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");", 
                "a = 10; b = 20;", 
                "t = TestPersistentNodeValues(); t = t.Add(a,b); p = t.Sum;",
                "a = 15; b = 25;"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN's
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            Guid guid1 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]));
            Guid guid2 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("p", 30);


            // Modify the 4th line to a = 15; b = 25;
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[3]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Expected value of Sum is 70 (30 + 15 +25)
            AssertValue("p", 70);

        }

        [Test]
        public void TestCodeblockModification06()
        {
            List<string> codes = new List<string>() 
            {
                "a = b = 1;",
                "b = 1; a = b;"
            };

            List<Subtree> added = new List<Subtree>();
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);


            // Modify the CBN
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);

        }

        [Test]
        public void TestCodeblockModification07()
        {
            List<string> codes = new List<string>() 
            {
                "a = b = 1;",
                "b = 2; a = b;"
            };

            List<Subtree> added = new List<Subtree>();
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);


            // Modify the CBN
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 2);

        }

        [Test]
        [Category("Failure")]
        public void TestCodeblockModification08()
        {
            // Tracked in: http://adsk-oss.myjetbrains.com/youtrack/issue/MAGN-4160

            List<string> codes = new List<string>() 
            {
                "a = 1;",
                "x = a; x = x + 1;",
                "a = 2;"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("x", 2);


            // Modify the CBN
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("x", 3);
        }

        [Test]
        public void TestCodeblockModification09()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");",
                "x = 1; p = DummyPoint.ByCoordinates(x, 0.0, 0.0); p = p.Translate(0,5,0);",
                "x = 1; p = DummyPoint.ByCoordinates(x, 0.0, 0.0); p = p.Translate(0,5,0); b = p.Y;"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN and run import stmt
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Add new line
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Add new line
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("b", 5.0);
        }

        [Test]
        public void TestCodeblockModification10()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");",
                "x = 1; p = DummyPoint.ByCoordinates(x, 0.0, 0.0);",
                "x = 1; p = DummyPoint.ByCoordinates(x, 0.0, 0.0); p = p.Translate(0,5,0);",
                "x = 1; p = DummyPoint.ByCoordinates(x, 0.0, 0.0); p = p.Translate(0,5,0); b = p.Y;"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN and run import stmt
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Add new line
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Add new line
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);


            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[3]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("b", 5.0);
        }


        [Test]
        public void TestCodeblockModification11()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""DesignScriptBuiltin.dll"");import(""FFITarget.dll"");",
                "x = 0..2; p = DummyPoint.ByCoordinates(x, 0.0, 0.0); p[0] = p[0].Translate(0,5,0);",
                "x = 0..2; p = DummyPoint.ByCoordinates(x, 0.0, 0.0); p[0] = p[0].Translate(0,5,0); b = p[0].Y;"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN and run import stmt
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Add new line
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Add new line
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("b", 5.0);
        }

        [Test]
        public void TestCodeblockModification12()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""DesignScriptBuiltin.dll"");import(""FFITarget.dll"");",
                "x = 0..2; p = DummyPoint.ByCoordinates(x, 0.0, 0.0);",
                "x = 0..2; p = DummyPoint.ByCoordinates(x, 0.0, 0.0); p[0] = p[0].Translate(0,5,0);",
                "x = 0..2; p = DummyPoint.ByCoordinates(x, 0.0, 0.0); p[0] = p[0].Translate(0,5,0); b = p[0].Y;"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN and run import stmt
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Add new line
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Add new line
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);


            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[3]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("b", 5.0);
        }

        [Test]
        public void TestCodeblockModification13()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");",
                "a = 1;",
                "a = 10;",
                "p = DummyPoint.ByCoordinates(x, 0.0, 0.0); i = p.X;",
                "x = a; p = DummyPoint.ByCoordinates(x, 0.0, 0.0); i = p.X;",
            };

            List<Subtree> added = new List<Subtree>();

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();

            // Create CBN and run import stmt
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Add new lines
            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[3]));
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Connect Point to 'a'
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[4]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Modify x
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("i", 10.0);
        }


        [Test]
        public void TestCodeblockModification14()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");",
                "a = 1;",
                "a = 10;",
                "p = DummyPoint.ByCoordinates(x, 0.0, 0.0); i = p.X;",
                "p = DummyPoint.ByCoordinates(x, 0.0, 0.0); i = p.X; x = a;",
            };

            List<Subtree> added = new List<Subtree>();

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();

            // Create CBN and run import stmt
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Add new lines
            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[3]));
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Connect Point to 'a'
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[4]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Modify x
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("i", 10.0);
        }

        [Test]
        public void TestCodeblockModification15()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",
                "x = a;",
                "a = 2;"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("x", 1);


            // Modify the CBN
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("x", 2);
        }

        [Test]
        public void TestCodeblockModification16()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");",
                "y = 10.0;",
                "p = DummyPoint.ByCoordinates(0.0, 0.0, 0.0);",
                "i = p.Y;",
                "p = DummyPoint.ByCoordinates(0.0, y, 0.0);"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();
            Guid guid4 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();

            // Create CBN and run import stmt
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);


            // Create a CBN with a point
            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));

            // Create a CBN that checks the value of p.Y
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[3]));

            // Execute
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("i", 0.0);


            // Create a CBN defining 'y'
            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[1]));
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("y", 10.0);

            // Connect CBN to point
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[4]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("i", 10.0);

            // Disconnect point
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("i", 0.0);

            // Delete CBN
            List<Subtree> deleted = new List<Subtree>();
            deleted.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[1]));
            syncData = new GraphSyncData(deleted, null, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("i", 0.0);
        }

        [Test]
        public void TestCodeBlockModification17()
        {
            // MAGN-10790
            List<string> codes = new List<string>()
            {
                "x = 3;x =6;",
                "x = 6;x = 3;"
            };

            Guid guid = System.Guid.NewGuid();

            List<Subtree> subtrees = new List<Subtree>();
            subtrees.Add(TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, subtrees, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("x", 6);

            subtrees.Clear();
            subtrees.Add(TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, subtrees);
            liveRunner.UpdateGraph(syncData);
            AssertValue("x", 3);
        }

        [Test]
        public void TestCodeBlockModification18()
        {
            // MAGN-3184
            List<string> codes = new List<string>()
            {
                "b = a;a = 3; a = 5;",
                "b = a;a = 3;"
            };

            Guid guid = System.Guid.NewGuid();

            List<Subtree> subtrees = new List<Subtree>();
            subtrees.Add(TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, subtrees, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 5);

            subtrees.Clear();
            subtrees.Add(TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, subtrees);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 3);
        }

        [Test]
        public void TestCodeBlockDeleteLine01()
        {
            // Tracked in: http://adsk-oss.myjetbrains.com/youtrack/issue/MAGN-4159
            List<string> codes = new List<string>() 
            {                    
                "a = 2;",
                "def f(x){return = x;} b = a; p = f(b);",
                "def f(x){return = x;}"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();

            // Create CBNs
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("p", 2);

            // Modify CBN2 - Remove the line that calls the function
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            var mirror = liveRunner.InspectNodeValue("p");

            Assert.IsTrue(mirror.GetData().IsNull);
        }

        [Test]
        public void TestEmptyCodeblock01()
        {
            List<string> codes = new List<string>() 
            {
                "a = b = 1;",
                "b = 1; a = b;"
            };

            // Simulate an empty codeblock
            List<Subtree> added = new List<Subtree>();
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, ""));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Modify the CBN
            List<Subtree> modified = new List<Subtree>();
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);

            // Modify the CBN
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);

        }

        [Test]
        public void TestEmptyCodeblock02()
        {
            List<string> codes = new List<string>() 
            {
                "a = b = 1;",
                "b = 2; a = b;"
            };

            // Simulate an empty codeblock
            List<Subtree> added = new List<Subtree>();
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, ""));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Modify the CBN
            List<Subtree> modified = new List<Subtree>();
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);

            // Modify the CBN
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 2);

        }

        [Test]
        public void TestDeleteNode02()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",
                "b = 2;",
                "c = a;",
                "c = b;",
            };

            List<Subtree> added = new List<Subtree>();

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();

            // Create a and b
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));

            // Connect a to c 
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("c", 1);

            // Connect b to c 
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[3]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("c", 2);

            // Delete first node
            List<Subtree> deleted = new List<Subtree>();

            // Mark the CBN that uses f as modified
            deleted.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));

            syncData = new GraphSyncData(deleted, null, null);
            liveRunner.UpdateGraph(syncData);

            // c should not have changed
            AssertValue("c", 2);

        }

        [Test]
        public void TestDeleteNode03()
        {
            List<string> codes = new List<string>() 
            {
                "p = DummyPoint.ByCoordinates(0,0,0);"
            };

            List<Subtree> added = new List<Subtree>();

            // Create a node
            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);


            // Delete the node
            List<Subtree> deleted = new List<Subtree>();
            deleted.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            syncData = new GraphSyncData(deleted, null, null);
            liveRunner.UpdateGraph(syncData);

            var mirror = liveRunner.InspectNodeValue("p");
            Assert.IsTrue(mirror.GetData().IsNull);

        }

        [Test]
        public void TestCachingSSA01()
        {
            List<string> codes = new List<string>() 
            {
                "a = 1;",
                "a = a + 1;"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("a", 2);

        }

        [Test]
        [Category("Failure")]
        public void TestCachingSSA02()
        {
            // Tracked in: http://adsk-oss.myjetbrains.com/youtrack/issue/MAGN-4158
            // Executing function SSA statement that was not modified


            List<string> codes = new List<string>() 
            {
                "global = 0; def f(i:int) { return = i; } def g(j:int) { global = global + 1; return = j; }",
                "x = 1;",               // Simulate input to function in this CBN
                "z = 10;",              // Simulate another input to the function
                "a = f(x) + g(2);",     // CBN with function call 
                "a = f(z) + g(2);"      // Same CBN with function call where the input to function 'f' was changed
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();
            Guid guid4 = System.Guid.NewGuid();
            Guid guid5 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[3]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("a", 3);
            AssertValue("global", 1);


            // Modify the function call CBN so it connects to the input 'z'
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid5, codes[4]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("a", 12);

            // Verify that function 'g' was not re-executed
            AssertValue("global", 1);
        }

        [Test]
        [Category("DSDefinedClass_Ported")]
        public void TestExecution()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");a=10;b=20;c=30;",
                "p = DummyPoint.ByCoordinates(a,b,c);",
                "x = p.X; "
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 10.0);
        }



        [Test]
        public void RegressMAGN747_01()
        {
            List<string> codes = new List<string>() 
            {
                "a = b = 42;",
                "b = a = 24;"
            };

            Guid guid = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            {
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("a", 42);
                AssertValue("b", 42);
            }

            List<Subtree> modified = new List<Subtree>();
            {
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                AssertValue("a", 24);
                AssertValue("b", 24);
            }

            modified = new List<Subtree>();
            {
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                AssertValue("a", 42);
                AssertValue("b", 42);
            }

            modified = new List<Subtree>();
            {
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                AssertValue("a", 24);
                AssertValue("b", 24);
            }
        }

        [Test]
        public void RegressMAGN747_02()
        {
            List<string> codes = new List<string>() 
            {
                "a1 = b1 = 42;",
                "b2 = a2 = 24;",
                "a2 = b2 = 42;"
            };

            // Add CBN1 a1 = b1 = 42;
            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            {
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("a1", 42);
                AssertValue("b1", 42);
            }


            // Add CBN2 a2 = b2 = 24;
            Guid guid2 = System.Guid.NewGuid();
            added = new List<Subtree>();
            {
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("a2", 24);
                AssertValue("b2", 24);
            }

            // Modify CBN2 to a2 = b2 = 42;
            List<Subtree> modified = new List<Subtree>();
            {
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                AssertValue("a2", 42);
                AssertValue("b2", 42);
            }

            // Modify CBN2 a2 = b2 = 24;
            modified = new List<Subtree>();
            {
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                AssertValue("a2", 24);
                AssertValue("b2", 24);
            }
        }

        [Test]
        public void TestDoubleAssignment01()
        {
            List<string> codes = new List<string>() 
            {
                "a = b = 1;",
                "b = a = 2;"
            };

            // Add CBN1 a1 = b1 = 42;
            Guid guid = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            {
                added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));

                var syncData = new GraphSyncData(null, added, null);
                liveRunner.UpdateGraph(syncData);

                AssertValue("a", 1);
                AssertValue("b", 1);
            }



            // Modify CBN2 to a2 = b2 = 42;
            List<Subtree> modified = new List<Subtree>();
            {
                modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

                var syncData = new GraphSyncData(null, null, modified);
                liveRunner.UpdateGraph(syncData);

                AssertValue("a", 2);
                AssertValue("b", 2);
            }
        }

        [Test]
        public void TestPythonCodeExecution()
        {
            var enginePath = Path.Combine(
                AppContext.BaseDirectory,
                @"Built-In Packages\packages\PythonNet3Engine\extra\DSPythonNet3.dll");
            Assert.That(File.Exists(enginePath), "DSPythonNet3.dll not found: " + enginePath);
            var dsImportPath = enginePath.Replace(@"\", @"\\");
            var importCode = $"import(\"{dsImportPath}\");";

            List<string> codes = new List<string>() 
            {
                importCode,
                @"x = DSPythonNet3.DSPythonNet3Evaluator.EvaluatePythonScript(""# Default imports

#The inputs to this node will be stored as a list in the IN variable.
dataEnteringNode = IN

#Assign your output to the OUT variable
OUT = 1"", [""IN""], [[]]); x = x;",
                            @"x = DSPythonNet3.DSPythonNet3Evaluator.EvaluatePythonScript(""# Default imports

#The inputs to this node will be stored as a list in the IN variable.
dataEnteringNode = IN

#Assign your output to the OUT variable
OUT = 100"", [""IN""], [[]]); x = x;"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 1);


            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 100);
        }

        [Test]
        public void TestEmptyArray()
        {
            List<string> codes = new List<string>() 
            {
                @"def foo(i:int, j : var[]..[]) { return = i; }",
                @"x = 1; p = foo(x, [[]]);",
                @"x = 10;"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);



            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
        }

       
        [Test]
        public void TestReExecute01()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");TestUpdateCount.Reset();", 
                "p = TestUpdateCount.Ctor(10,20);",
                "a = p.UpdateCount;"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN1 for import
            Guid guid1 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Create CBN2 to use TestCount
            Guid guid2 = System.Guid.NewGuid();
            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));


            // Create CBN3 to check value of TestCount
            Guid guid3 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);


            // Modify CBN2 with same contents with ForceExecution flag set
            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]);
            subtree.ForceExecution = true;
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 2);
        }

        [Test]
        public void TestReExecute02()
        {
            List<string> codes = new List<string>() 
            {
                @"a = 1;", 
                @"a = 2;"
            };

            List<Subtree> added = new List<Subtree>();

            Guid guid = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);

            // Modify
            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 2);
        }

        [Test]
        public void TestReExecuteOnModifiedNode01()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll""); TestUpdateCount.Reset();", 
                "p = TestUpdateCount.Ctor(10,20);",
                "a = p.UpdateCount + p.Val;",
                "p = TestUpdateCount.Ctor(10,30);"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN1 for import
            Guid guid1 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Create CBN2 to use TestCount
            Guid guid2 = System.Guid.NewGuid();
            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));


            // Create CBN3 to check value of TestCount
            Guid guid3 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 31);


            // Modify CBN2 with new contents with ForceExecution flag set
            // This incremenets the count from the FFI lib. 
            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[3]);
            subtree.ForceExecution = true;
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 42);
        }

        [Test]
        public void ForceExecutedSubtreeWithChangedInputDoesNotKeepOldStatement()
        {
            // DYN-11208: a node whose input was rewired, in a run that force-executes every node.
            List<string> codes = new List<string>()
            {
                @"import(""FFITarget.dll"");TestUpdateCount.Reset();",
                "s1 = 10;",
                "s2 = 20;",
                "p = TestUpdateCount.Ctor(s1, 20);",
                "a = p.UpdateCount; v = p.Val;",
                "p = TestUpdateCount.Ctor(s2, 20);"
            };

            Guid importGuid = System.Guid.NewGuid();
            Guid s1Guid = System.Guid.NewGuid();
            Guid s2Guid = System.Guid.NewGuid();
            Guid pGuid = System.Guid.NewGuid();
            Guid resultGuid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(importGuid, codes[0]));
            liveRunner.UpdateGraph(new GraphSyncData(null, added, null));

            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(s1Guid, codes[1]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(s2Guid, codes[2]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(pGuid, codes[3]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(resultGuid, codes[4]));
            liveRunner.UpdateGraph(new GraphSyncData(null, added, null));
            AssertValue("a", 1);
            AssertValue("v", 30);

            Func<string, List<Subtree>> forceExecuteAll = pCode =>
            {
                var modified = new List<Subtree>();
                foreach (var pair in new[]
                {
                    Tuple.Create(s1Guid, codes[1]),
                    Tuple.Create(s2Guid, codes[2]),
                    Tuple.Create(pGuid, pCode),
                    Tuple.Create(resultGuid, codes[4])
                })
                {
                    Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(pair.Item1, pair.Item2);
                    subtree.ForceExecution = true;
                    subtree.DeltaComputation = true;
                    subtree.IsInput = pair.Item1 == s1Guid || pair.Item1 == s2Guid;
                    modified.Add(subtree);
                }
                return modified;
            };

            // Rewire p from s1 to s2 and force-execute every node.
            liveRunner.UpdateGraph(new GraphSyncData(null, null, forceExecuteAll(codes[5])));
            AssertValue("a", 2);
            AssertValue("v", 40);

            // Force-execute every node again with no changes. p must run exactly once more.
            liveRunner.UpdateGraph(new GraphSyncData(null, null, forceExecuteAll(codes[5])));
            AssertValue("a", 3);
            AssertValue("v", 40);
        }

        [Test]
        public void ReproMAGN3551()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");", 
                "a = DummyPoint.ByCoordinates(0,1,2);",
                "b = DummyPoint.ByCoordinates(1,2,3);",
                "a_in = a; b_in = b; c = DummyLine.ByStartPointEndPoint(a,b);"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN1 for import
            Guid guid1 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Create CBN2 to create a = 
            Guid guid2 = System.Guid.NewGuid();
            added = new List<Subtree>();

            Subtree cbn2 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]);
            added.Add(cbn2);

            // Create CBN3 to create b = 
            Guid guid3 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));

            // Create CBN4 to create c = 
            Guid guid4 = System.Guid.NewGuid();
            Subtree cbn4 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[3]);
            added.Add(cbn4);

            //Run
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            var mirror = liveRunner.InspectNodeValue("a");
            MirrorData data = mirror.GetData();

            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyPoint));

            //Delete a =
            syncData = new GraphSyncData(new List<Subtree>() { cbn2 }, null, null);
            //Run            
            liveRunner.UpdateGraph(syncData);


            //Create a = 
            syncData = new GraphSyncData(null, new List<Subtree>() { cbn2 }, null);

            //Run
            liveRunner.UpdateGraph(syncData);

            //Delete a_in = ...
            syncData = new GraphSyncData(new List<Subtree>() { cbn4 }, null, null);

            //Run
            liveRunner.UpdateGraph(syncData);

            //The output of A should still be a point, but it isn't it's now the stack pointer
            mirror = liveRunner.InspectNodeValue("a");
            data = mirror.GetData();
            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyPoint));


        }

        [Test]
        public void ReproMAGN3576()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");", 
                "t_0_a = DummyPoint.ByCoordinates(0,1,8);",
                "t_0_b = DummyPoint.ByCoordinates(0,1,2);",
                "a_6 = t_0_b; b_6 = t_0_a; t_0_7 = DummyLine.ByStartPointEndPoint(a_6,b_6);"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN1 for import
            Guid guid1 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Create CBN2 to create a = 
            Guid guid2 = System.Guid.NewGuid();
            added = new List<Subtree>();

            Subtree cbn2 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]);
            added.Add(cbn2);

            // Create CBN3 to create b = 
            Guid guid3 = System.Guid.NewGuid();
            Subtree cbn3 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]);
            added.Add(cbn3);

            // Create CBN4 to create c = 
            Guid guid4 = System.Guid.NewGuid();
            Subtree cbn4 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[3]);
            added.Add(cbn4);

            //Run
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            var mirror = liveRunner.InspectNodeValue("t_0_a");
            MirrorData data = mirror.GetData();

            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyPoint));


            //Delete CBN4
            syncData = new GraphSyncData(new List<Subtree>() { cbn4 }, null, null);
            //Run            
            liveRunner.UpdateGraph(syncData);


            //Create a = 
            syncData = new GraphSyncData(null, new List<Subtree>() { cbn4 }, null);

            //Run
            liveRunner.UpdateGraph(syncData);



            //Delete CBN3
            //Modify CBN4 to set in arg from CBN 3 to be null
            Subtree newCBN4 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, "a_6 = null; b_6 = t_0_a; t_0_7 = DummyLine.ByStartPointEndPoint(a_6,b_6);");
            syncData = new GraphSyncData(new List<Subtree>() { cbn3 }, null, new List<Subtree> { newCBN4 });

            //Run
            liveRunner.UpdateGraph(syncData);



            //Recreate CBN3
            //Set CBN4 back to what it was
            syncData = new GraphSyncData(null, new List<Subtree> { cbn3 }, new List<Subtree> { cbn4 });
            liveRunner.UpdateGraph(syncData);


            //The output of A should still be a point, but it isn't it's now the stack pointer
            mirror = liveRunner.InspectNodeValue("t_0_a");
            data = mirror.GetData();
            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyPoint));

            mirror = liveRunner.InspectNodeValue("t_0_b");
            data = mirror.GetData();
            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyPoint));


            mirror = liveRunner.InspectNodeValue("t_0_7");
            data = mirror.GetData();
            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyLine));
        }

        [Test]
        public void ReproMAGN3576Ext()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");", 
                "t_0_a = DummyPoint.ByCoordinates(0,1,8);",
                "t_0_e = DummyPoint.ByCoordinates(0,1,2);",
                "a_6 = t_0_e; b_6 = t_0_a; t_0_6 = DummyLine.ByStartPointEndPoint(a_6,b_6);"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN1 for import
            Guid guid1 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Create CBN2 to create a = 
            Guid guid2 = System.Guid.NewGuid();
            added = new List<Subtree>();

            Subtree cbn2 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]);
            added.Add(cbn2);

            // Create CBN3 to create b = 
            Guid guid3 = System.Guid.NewGuid();
            Subtree cbn3 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]);
            added.Add(cbn3);

            // Create CBN4 to create c = 
            Guid guid4 = System.Guid.NewGuid();
            Subtree cbn4 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[3]);
            added.Add(cbn4);

            //Run
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            var mirror = liveRunner.InspectNodeValue("t_0_a");
            MirrorData data = mirror.GetData();

            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyPoint));


            //Delete CBN4
            syncData = new GraphSyncData(new List<Subtree>() { cbn4 }, null, null);
            //Run            
            liveRunner.UpdateGraph(syncData);


            //Create a = 
            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbn4 });

            //Run
            liveRunner.UpdateGraph(syncData);



            //Delete CBN3
            //Modify CBN4 to set in arg from CBN 3 to be null
            Subtree newCBN4 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, "a_6 = null; b_6 = t_0_a; t_0_6 = DummyLine.ByStartPointEndPoint(a_6,b_6);");
            syncData = new GraphSyncData(new List<Subtree>() { cbn3 }, null, new List<Subtree> { newCBN4 });

            //Run
            liveRunner.UpdateGraph(syncData);




            //Recreate CBN3
            //Set CBN4 back to what it was
            syncData = new GraphSyncData(null, null, new List<Subtree> { cbn3, cbn4 });
            liveRunner.UpdateGraph(syncData);


            //Delete CBN4
            syncData = new GraphSyncData(new List<Subtree>() { cbn4 }, null, null);
            //Run            
            liveRunner.UpdateGraph(syncData);


            //Create a = 
            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbn4 });

            //Run
            liveRunner.UpdateGraph(syncData);



            //The output of A should still be a point, but it isn't it's now the stack pointer
            mirror = liveRunner.InspectNodeValue("t_0_a");
            data = mirror.GetData();
            Console.WriteLine(data);
            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyPoint));

            mirror = liveRunner.InspectNodeValue("t_0_e");
            data = mirror.GetData();
            Console.WriteLine(data);

            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyPoint));


            mirror = liveRunner.InspectNodeValue("t_0_6");
            data = mirror.GetData();
            Console.WriteLine(data);

            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyLine));
        }

        [Test]
        public void ReproMAGN3551Ext()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll"");", 
                "a = DummyPoint.ByCoordinates(0,1,2);",
                "b = DummyPoint.ByCoordinates(1,2,3);",
                "a_in = a; b_in = b; c = DummyLine.ByStartPointEndPoint(a,b);"
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN1 for import
            Guid guid1 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Create CBN2 to create a = 
            Guid guid2 = System.Guid.NewGuid();
            added = new List<Subtree>();

            Subtree cbn2 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]);
            added.Add(cbn2);

            // Create CBN3 to create b = 
            Guid guid3 = System.Guid.NewGuid();
            Subtree cbn3 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]);
            added.Add(cbn3);

            // Create CBN4 to create c = 
            Guid guid4 = System.Guid.NewGuid();
            Subtree cbn4 = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[3]);
            added.Add(cbn4);

            //Run
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            var mirror = liveRunner.InspectNodeValue("a");
            MirrorData data = mirror.GetData();

            liveRunner.InspectNodeValue("a").GetData();
            liveRunner.InspectNodeValue("b").GetData();
            liveRunner.InspectNodeValue("c").GetData();


            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyPoint));

            //Delete c =
            syncData = new GraphSyncData(new List<Subtree>() { cbn4 }, null, null);
            //Run            
            liveRunner.UpdateGraph(syncData);

            liveRunner.InspectNodeValue("a").GetData();
            liveRunner.InspectNodeValue("b").GetData();


            //Create c = 
            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbn4 });

            //Run
            liveRunner.UpdateGraph(syncData);

            liveRunner.InspectNodeValue("a").GetData();
            liveRunner.InspectNodeValue("b").GetData();
            liveRunner.InspectNodeValue("c").GetData();

            //Delete b_in = ...
            Subtree cbn4New = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4,
                                                    "a_in = a; b_in = null; c = DummyLine.ByStartPointEndPoint(a,b);");
            syncData = new GraphSyncData(new List<Subtree>() { cbn3 }, null, new List<Subtree>() { cbn4New });

            //Run
            liveRunner.UpdateGraph(syncData);

            liveRunner.InspectNodeValue("a").GetData();
            liveRunner.InspectNodeValue("c").GetData();

            //Reset CBN 3 and 4
            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbn3, cbn4 });

            //Run
            liveRunner.UpdateGraph(syncData);

            liveRunner.InspectNodeValue("a").GetData();
            liveRunner.InspectNodeValue("b").GetData();
            liveRunner.InspectNodeValue("c").GetData();

            //Delete c =
            syncData = new GraphSyncData(new List<Subtree>() { cbn4 }, null, null);
            //Run            
            liveRunner.UpdateGraph(syncData);

            liveRunner.InspectNodeValue("a").GetData();
            liveRunner.InspectNodeValue("b").GetData();

            //Create c = 
            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbn4 });

            //Run
            liveRunner.UpdateGraph(syncData);

            liveRunner.InspectNodeValue("a").GetData();
            liveRunner.InspectNodeValue("b").GetData();
            liveRunner.InspectNodeValue("c").GetData();

            //The output of A should still be a point, but it isn't it's now the stack pointer
            mirror = liveRunner.InspectNodeValue("a");
            data = mirror.GetData();
            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyPoint));

            mirror = liveRunner.InspectNodeValue("c");
            data = mirror.GetData();
            Assert.IsTrue(data.Data.GetType() == typeof(FFITarget.DummyLine));

        }


        [Test]
        public void ReproMAGNXXX()
        {
            List<string> codes = new List<string>()
                {
                    @"import(""FFITarget.dll""); 
                    import(""FunctionObject.ds"");",
                    "t0 = 0;",
                    "v0 = FFITarget.DummyPoint.ByCoordinates(t0, t0, t0);"
                };

            List<Subtree> added = new List<Subtree>();

            // Create CBN0 for import
            Guid guid0 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid0, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            //astLiveRunner.UpdateGraph(syncData);

            // Create cbnNum to create t0 = 0
            Guid guid1 = System.Guid.NewGuid();
            //added = new List<Subtree>();

            Subtree cbnNum = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]);
            added.Add(cbnNum);

            // Create CBN2 to create v0 = 
            Guid guid2 = System.Guid.NewGuid();
            Subtree cbnPt = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]);
            Subtree cbnDel = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2,
                "v0 = Function(FFITarget.DummyPoint.ByCoordinates, 3, [], [null, null, null], true);");

            added.Add(cbnPt);

            //Run
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            Assert.IsTrue((long)liveRunner.InspectNodeValue("t0").GetData().Data == 0);
            Assert.IsTrue(liveRunner.InspectNodeValue("v0").GetData().Data.GetType() == typeof(FFITarget.DummyPoint));


            //Del and reset the cbnPt
            syncData = new GraphSyncData(new List<Subtree>() { cbnPt }, null, null);
            liveRunner.UpdateGraph(syncData);

            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbnPt });
            liveRunner.UpdateGraph(syncData);


            //Del and reset the cbnNum
            syncData = new GraphSyncData(new List<Subtree>() { cbnNum }, null, new List<Subtree>() { cbnDel });
            liveRunner.UpdateGraph(syncData);

            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbnNum, cbnPt });
            liveRunner.UpdateGraph(syncData);


            //Del and reset the cbnPt
            syncData = new GraphSyncData(new List<Subtree>() { cbnPt }, null, null);
            liveRunner.UpdateGraph(syncData);

            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbnPt });
            liveRunner.UpdateGraph(syncData);


            //Del and reset the cbnPt
            syncData = new GraphSyncData(new List<Subtree>() { cbnPt }, null, null);
            liveRunner.UpdateGraph(syncData);

            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbnPt });
            liveRunner.UpdateGraph(syncData);



            //Del and reset the cbnPt
            syncData = new GraphSyncData(new List<Subtree>() { cbnPt }, null, null);
            liveRunner.UpdateGraph(syncData);

            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbnPt });
            liveRunner.UpdateGraph(syncData);




            //Del and reset the cbnNum
            syncData = new GraphSyncData(new List<Subtree>() { cbnNum }, null, new List<Subtree>() { cbnDel });
            liveRunner.UpdateGraph(syncData);

            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbnNum, cbnPt });
            liveRunner.UpdateGraph(syncData);




            //Del and reset the cbnPt
            syncData = new GraphSyncData(new List<Subtree>() { cbnPt }, null, null);
            liveRunner.UpdateGraph(syncData);

            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbnPt });
            liveRunner.UpdateGraph(syncData);




            //Del and reset the cbnPt
            syncData = new GraphSyncData(new List<Subtree>() { cbnPt }, null, null);
            liveRunner.UpdateGraph(syncData);

            syncData = new GraphSyncData(null, null, new List<Subtree>() { cbnPt });
            liveRunner.UpdateGraph(syncData);

            Assert.IsTrue((long)liveRunner.InspectNodeValue("t0").GetData().Data == 0);
            Assert.IsTrue(liveRunner.InspectNodeValue("v0").GetData().Data.GetType() == typeof(FFITarget.DummyPoint));


        }

        [Test]
        public void ReproMAG3600()
        {
            List<string> codes = new List<string>()
                {
                    @"import(""FFITarget.dll""); 
                    import(""FunctionObject.ds"");",
                    "t0 = 0;",
                    "v0 = FFITarget.DummyPoint.ByCoordinates(t0, t0, t0);"
                };

            List<Subtree> added = new List<Subtree>();

            // Create CBN0 for import
            Guid guid0 = System.Guid.NewGuid();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid0, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            //astLiveRunner.UpdateGraph(syncData);

            // Create cbnNum to create t0 = 0
            Guid guid1 = System.Guid.NewGuid();
            //added = new List<Subtree>();

            Subtree cbnNum = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]);
            added.Add(cbnNum);

            // Create CBN2 to create v0 = 
            Guid guid2 = System.Guid.NewGuid();
            Subtree cbnPt = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]);
            Subtree cbnDel = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2,
                "v0 = Function(FFITarget.DummyPoint.ByCoordinates, 3, [], [null, null, null], true);");

            added.Add(cbnPt);

            //Run
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            Assert.IsTrue((long)liveRunner.InspectNodeValue("t0").GetData().Data == 0);
            Assert.IsTrue(liveRunner.InspectNodeValue("v0").GetData().Data.GetType() == typeof(FFITarget.DummyPoint));


            Random rand = new Random(876);

            for (int i = 0; i < 100; i++)
            {
                Console.WriteLine(i);

                if (rand.NextDouble() < 0.5)
                {
                    Console.WriteLine("CBN Pt");

                    //Del and reset the cbnPt
                    syncData = new GraphSyncData(new List<Subtree>() { cbnPt }, null, null);
                    liveRunner.UpdateGraph(syncData);

                    syncData = new GraphSyncData(null, null, new List<Subtree>() { cbnPt });
                    liveRunner.UpdateGraph(syncData);
                }
                else
                {
                    Console.WriteLine("CBN Num");


                    //Del and reset the cbnNum
                    syncData = new GraphSyncData(new List<Subtree>() { cbnNum }, null, new List<Subtree>() { cbnDel });
                    liveRunner.UpdateGraph(syncData);

                    syncData = new GraphSyncData(null, null, new List<Subtree>() { cbnNum, cbnPt });
                    liveRunner.UpdateGraph(syncData);

                }



                Assert.IsTrue(liveRunner.InspectNodeValue("t0").GetData().Data != null);
                Assert.IsTrue((long)liveRunner.InspectNodeValue("t0").GetData().Data == 0);
                Assert.IsTrue(liveRunner.InspectNodeValue("v0").GetData().Data.GetType() ==
                              typeof(FFITarget.DummyPoint));

            }

        }

        [Test]
        public void TestImperativeExecution01()
        {
            List<string> codes = new List<string>() 
            {
                "i = [Imperative] {a = 1;b = a;a = 10;return = b;}"
            };
            Guid guid = System.Guid.NewGuid();

            // add two nodes
            IEnumerable<int> index = Enumerable.Range(0, codes.Count);
            var added = index.Select(idx => ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[idx])).ToList();

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            ProtoCore.Mirror.RuntimeMirror mirror = liveRunner.InspectNodeValue("i");
            StackValue value = mirror.GetData().GetStackValue();
            Assert.AreEqual(value.IntegerValue, 1);
        }

        [Test]
        public void TestImperativeExecution02()
        {
            List<string> codes = new List<string>() 
            {
               @"
a = [Imperative]
{
    x = 2;
    return = x;
}
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 2);
        }

        [Test]
        public void TestImperativeExecution03()
        {
            List<string> codes = new List<string>() 
            {
               @"
a = [Imperative]
{
    x = 2;
    if (x > 2)
    {
        x = 10;
    }
    return = x;
}
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 2);
        }

        [Test]
        public void TestImperativeExecution04()
        {
            List<string> codes = new List<string>() 
            {
               @"
a = [Imperative]
{
    x = 2;
    if (x > 2)
    {
        x = 10;
    }
    else
    {
        x = 11;
    }
    return = x;
}
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 11);
        }

        [Test]
        public void TestImperativeExecution05()
        {
            List<string> codes = new List<string>() 
            {
               @"
a = [Imperative]
{
    x = 2;
    if (x > 1)
    {
        x = 10;
    }
    return = x;
}
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 10);
        }

        [Test]
        public void TestImperativeExecution06()
        {
            List<string> codes = new List<string>() 
            {
               @"import(""DesignScriptBuiltin.dll"");
a = [Imperative]
{
    x = 0;
    n = 1..5;
    for (i in n)
    {
        x = x + i;
    }
    return = x;
}
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 15);
        }

        [Test]
        public void TestImperativeExecution07()
        {
            List<string> codes = new List<string>() 
            {
               @"import(""DesignScriptBuiltin.dll"");
a = [Imperative]
{
    x = 0;
    n = 1..5;
    for (i in n)
    {
        x = x + i;
        break;
    }
    return = x;
}
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);
        }

        [Test]
        public void TestImperativeExecution08()
        {
            List<string> codes = new List<string>() 
            {
               @"
x = 10;
a = [Imperative]
{
    return = x + 1;
}
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 11);
        }


        [Test]
        public void TestImperativeDeltaExecution01()
        {
            List<string> codes = new List<string>() 
            {
               
@"
a = [Imperative]
{
    return = 1;
}
", 

@"
a = [Imperative]
{
    return = 2;
}
"
            };

            Guid guid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);

            // Modify the language block and verify
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("a", 2);
        }

        [Test]
        public void TestImperativeDeltaExecution02()
        {
            List<string> codes = new List<string>() 
            {
               
@"
a = [Imperative]
{
    x = 1;
    if (x > 1)
    {
        x = 10;
    }
    return = x;
}
", 

@"
a = [Imperative]
{
    x = 2;
    if (x > 1)
    {
        x = 10;
    }
    return = x;
}
"
            };

            Guid guid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);

            // Modify the language block and verify
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("a", 10);
        }

        [Test]
        public void TestImperativeDeltaExecution03()
        {
            List<string> codes = new List<string>() 
            {
               
@"
a = [Imperative]
{
    x = 1;
    if (x > 1)
    {
        x = 10;
    }
    return = x;
}
", 

@"
a = [Imperative]
{
    x = 1;
    if (x > 1)
    {
        x = 10;
    }
    else
    {
        x = 100;
    }
    return = x;
}
"
            };

            Guid guid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);

            // Modify the language block and verify
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("a", 100);
        }

        [Test]
        public void TestImperativeDeltaExecution04()
        {
            List<string> codes = new List<string>() 
            {
               
@"
a = [Imperative]
{
    x = 1;
    if (x > 0)
    {
        x = 10;
    }
    return = x;
}
", 

@"
a = [Imperative]
{
    x = 1;
    if (x > 0)
    {
        x = 100;
    }
    return = x;
}
"
            };

            Guid guid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 10);

            // Modify the language block and verify
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, codes[1]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("a", 100);
        }

        [Test]
        public void TestNestedLanguageBlockExecution01()
        {
            List<string> codes = new List<string>() 
            {
@"
r = [Imperative]
{
    if (true)
    {
        return = [Associative] { return = 42; }
    }
    return = null;
}
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", 42);
        }

        [Test]
        public void TestNestedLanguageBlockExecution02()
        {
            List<string> codes = new List<string>() 
            {
@"
def foo()
{
    return = [Associative]
    {
        return = [Imperative]
        {
            return = [Associative]
            {
                t = 1;
                return = t;
            }
        }
    }
}

a = foo();
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);
        }

        [Test]
        public void TestNestedLanguageBlockExecution03()
        {
            List<string> codes = new List<string>() 
            {
@"
def func()
{
    v = [Associative]
    {
        return = [Imperative]
        {
            t = false;
            if(true)
            {
                return = 1;
            }

            return = 2;
        }
    }
    return = v;
}

a = func();
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);
        }

        [Test]
        public void TestNestedLanguageBlockReExecution01()
        {
            List<string> codes = new List<string>() 
            {
@"
r = [Associative]
{
    return = [Imperative] 
    { 
        return = 1; 
    }
}
"
,
@"
r = [Associative]
{
    return = [Imperative] 
    { 
        return = 2; 
    }
}
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", 1);

            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", 2);
        }

        [Test]
        public void TestNestedLanguageBlockReExecution02()
        {
            List<string> codes = new List<string>() 
            {
               @"r = [Imperative]
               {
                   if (true)
                   {
                       return = [Associative] { return = 42; }
                   }
                   return = null;
               }",

               @"r = [Imperative]
               {
                   if (true)
                   {
                       return = [Associative] { return = 45; }
                   }
                   return = null;
               }"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", 42);

            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            AssertValue("r", 45);
        }

        [Test]
        public void TestNestedLanguageBlockReExecution03()
        {
            List<string> codes = new List<string>() 
            {
@"
a = [Associative]
{
    b = [Imperative]
    {
        return = 1 + 2; //  Modifying this line should re-execute the entire language block 'a = [Associative]{...}'
    }
    c = b + 10;
    return = c;
}
"
,
@"
a = [Associative]
{
    b = [Imperative]
    {
        return = 2 + 2; //  Modifying this line should re-execute the entire language block 'a = [Associative]{...}'
    }
    c = b + 10;
    return = c;
}
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 13);

            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 14);
        }
        [Test]
        public void TestNestedLanguageBlockReExecution04()
        {
            string code = @"
def func_1: var[]..[](x1 : var[]..[])
{
    x2 = x1;
    var_1 = [Associative]
    {
        return = [Imperative]
        {
            if (false)
            {
                var_2 = [Associative]
                {
                    return = [Imperative]
                    {
                        if(true)
                        {
                            return = x2;
                        }
                        else
                        {
                            x3 = 42;
                            return = x3;
                        }
                    }
                }

                return = var_2;
            }
            else
            {
                x4 = 1024;
                return = x4;
            }
        }
    }
    return = var_1;
}

x = 5;
r = func_1(x);
";

            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, code));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", 1024);
        }

        [Test]
        public void TestNestedLanguageBlockReExecution05()
        {
            string code = @"


def foo()
{
    x2 = 5;
    v1 = [Associative]
    {
        return = [Imperative]
        {
            if (false)
            { 
                v2 = [Associative]
                {
                    return = [Imperative]
                    {
                        if(true)
                        {
                            return = 10;
                        }
                        else
                        {
                            return = 15;
                        }
                    }
                }
                return = v2;
            }
            else
            {
                return = 20;
            }
        }
    }
    return = v1;
}

x = foo();
";

            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, code));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("x", 20);
        }


        [Test]
        public void TestNestedLanguageBlockReExecution06()
        {
            string code = @"

def foo()
{
    aa = 8;
    bb = aa;

    cc = [Associative]
    {
        return = [Imperative]
        {
            if(false)
            {
                return = [Associative]
                {
                    return = [Imperative]
                    {
                        return = bb;
                    }
                }
            }
        }
    }
    return = 16;
}

r = foo();
";

            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, code));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", 16);
        }

        [Test]
        public void TestNestedLanguageBlockReExecution07()
        {
            string code = @"
def func_11546f565974453bae527393c546bbff: var[]..[](x1 : var[]..[])
{
    tssa1 = x1;
    x1f = tssa1;
    tssa2 = x1f;
    x3 = tssa2;
    tssa3 = x3;
    x24 = tssa3;
    tssa3 = x24;
    x34 = tssa3;

    var_42 = [Associative]
    {
        return = [Imperative]
        {
            t1 = false;
            if(t1)
            {
                v1 = [Associative]
                {
                    return = [Imperative]
                    {
                        t2 = true;
                        if(t2)
                        {
                            x2 = x3;
                            x4 = x2;
                            return = x4;

                        }
                        else
                        {
                            x5 = 42;
                            return = x5;

                        }

                    }
                    ;

                }
                r1 = v1;
                x7 = r1;
                return = x7;

            }
            else
            {
                x8 = 1024;
                x9 = x8;
                x10 = x9;
                return = x10;
            }
        }
    }
    tssa4 = var_42;
    var_d = tssa4;
    tssa5 = var_d;
    return = tssa5;
}

x = 5;
r = func_11546f565974453bae527393c546bbff(x);
";

            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, code));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("r", 1024);
        }

        [Test]
        public void TestNestedLanguageBlockReExecution08()
        {
            string code = @"
def f(x)
{
    aa = [Imperative]
    {
        if(x <= 1)
        {
            return = [Associative]
            {
                bb = 1;
                return = bb;
            }
        }
        else
        {
            return = [Associative]
            {
                cc = f(x - 1) + x;   
                return = cc;
            }
        }
    }
    return = aa;
}

t = f(3);
";

            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, code));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("t", 6);
        }

        [Test]
        public void TestNestedLanguageBlockReExecution09()
        {
            string code = @"
def func_f417d5607cc14ef8bde1b821bada91da: var[]..[](x : var[]..[])
{
    t1 = 1;
    v1 = (x) <= (t1);
    v2 = [Imperative]
    {
        if(v1)
        {
            return = [Associative]
            {
                t2 = 1;
                return = t2;

            }
        }
        else
        {
            return = [Associative]
            {
                t3 = 1;
                v3 = (x) - (t3);
                v4 = func_f417d5607cc14ef8bde1b821bada91da(v3);
                v5 = (x) * (v4);
                return = v5;

            }
        }
    }
    v6 = v2;
    return = v6;
}

r = 4;
t = func_f417d5607cc14ef8bde1b821bada91da(r);
";

            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, code));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("t", 24);
        }

        [Test]
        public void TestNestedLanguageBlockReExecution10()
        {
            string code = @"
def foo: var[]..[](x : var[]..[])
{
    t0 = 1;
    cond= (x) <= (t0);
    v0 = [Imperative]
    {
        if(cond)
        {
            return = [Associative]
            {
                t1 = 1;
                return = t1;
            }
        }
        else
        {
            return = [Associative]
            {
                t2 = 1;
                v2 = (x) - (t2);
                v3 = foo(v2);
                v4 = (x) * (v3);
                return = v4;

            }
        }
    }
    v1 = v0;
    return = v1;
}

t = 5;
v = foo(t);
";

            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, code));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("v", 120);
        }


        [Test]
        public void TestNestedLanguageBlockReExecution11()
        {
            List<string> codes = new List<string>() 
            {
@"
    a = [Imperative]
    {
        return = 10;
    }

    b = [Imperative]
    {
    
        return = 20;
    }

    c = [Imperative]
    {
        d = 30;
        if (d == 0)
        {
            e = 40;
        }
        return = 50;
    }

    f = 60;
"
,
@"
    a = [Imperative]
    {
        return = 20;
    }

    b = [Imperative]
    {
    
        return = 30;
    }


    c = [Imperative]
    {
        d = 30;
        if (d == 0)
        {
            e = 40;
        }
        return = 60;
    }
",

@"
    f = 60;
"
            };

            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("f", 60);

            // Modify the CBN to remove the last line
            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 20);
            AssertValue("b", 30);
            AssertValue("c", 60);
            AssertValue("f", null);

            // Create a new CBN to add the removed line
            Guid guid2 = System.Guid.NewGuid();
            added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));
            syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("f", 60);

        }

        [Test]
        public void RegressMagn4659()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll""); p = DummyPoint.ByCoordinates(0.0, 0.0, 0.0);",
                "x = p.X;",
                "r = x;",
                "x = p.X();",
            };

            List<Subtree> added = new List<Subtree>();
            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();

            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            Assert.AreEqual(0, liveRunner.RuntimeCore.RuntimeStatus.WarningCount);

            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[3]));

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            Assert.AreEqual(1, liveRunner.RuntimeCore.RuntimeStatus.WarningCount);
            Assert.AreEqual(guid2, liveRunner.RuntimeCore.RuntimeStatus.Warnings.First().GraphNodeGuid);
        }


        [Test]
        public void TestTransactionUpdate01()
        {
            string code = @"
import(""FFITarget.dll""); 
TestUpdateCount.Reset();
x = 1;
y = 2;
p = TestUpdateCount.Ctor(x,y);
x = 10;
y = 20;
a = p.UpdateCount;
";
            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, code));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Update should only have happened twice
            AssertValue("a", 2);
        }

        [Test]
        public void TestTransactionUpdate02()
        {
            string code = @"
import(""FFITarget.dll"");
TestUpdateCount.Reset();
x = 1;
y = 2;
p = TestUpdateCount.Ctor(x,y);
x = 10;
y = 20;
x = 30;
y = 40;
a = p.UpdateCount;
";
            Guid guid1 = System.Guid.NewGuid();
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, code));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Update should only have happened twice
            AssertValue("a", 2);
        }

        [Test]
        public void TestTransactionUpdate03()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll""); TestUpdateCount.Reset();", 
                "x = 1; y = 2;",
                "p = TestUpdateCount.Ctor(x,y);",
                "a = p.UpdateCount;",
                "x = 10; y = 20;",
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN1 for import
            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();
            Guid guid4 = System.Guid.NewGuid();

            // Create CBN1 for import
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            // Create CBN2 for x and y
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            // Create CBN3 for TestCount constructor
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));
            // Create CBN4 for UpdateCount
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[3]));

            // Verify that UpateCount is only called once
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);


            // Modify CBN2 with same contents with ForceExecution flag set
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[4]);
            List<Subtree> modified = new List<Subtree>();
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 2);
        }

        [Test]
        public void TestTransactionUpdate04()
        {
            List<string> codes = new List<string>() 
            {
                @"import(""FFITarget.dll""); TestUpdateCount.Reset();", 
                "x = 1;",
                "p = TestUpdateCount.Ctor(x,0);",
                "a = p.UpdateCount;",
                "x = 10;",
            };

            List<Subtree> added = new List<Subtree>();

            // Create CBN1 for import
            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();
            Guid guid4 = System.Guid.NewGuid();

            // Create CBN1 for import
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            // Create CBN2 for x and y
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            // Create CBN3 for TestCount constructor
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));
            // Create CBN4 for UpdateCount
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[3]));

            // Verify that UpateCount is only called once
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 1);


            // Modify CBN2 
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[4]);
            List<Subtree> modified = new List<Subtree>();
            modified.Add(subtree);

            // Modify CBN3 with same contents with ForceExecution flag set
            subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]);
            subtree.ForceExecution = true;
            modified.Add(subtree);

            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("a", 2);
        }

        [Test]
        public void TestUnboundVariableWarning01()
        {
            // Test that there are no warnings because the unbound variable is resolved downstream
            string code = 
            @"
            a = b; 
            b = 1;
            ";
        
            Guid guid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, code));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            Assert.AreEqual(0, liveRunner.RuntimeCore.RuntimeStatus.WarningCount);
        }

        [Test]
        public void TestUnboundVariableWarning02()
        {
            // Test that there are no warnings because the unbound variable is resolved downstream
            string code =
            @"
            a = b; 
            b = c; 
            c = 1;
            ";

            Guid guid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, code));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            Assert.AreEqual(0, liveRunner.RuntimeCore.RuntimeStatus.WarningCount);
        }

        [Test]
        public void RegressMAGN5353()
        {
            // This test case tries to verify that when a FFI object is deleted, 
            // the corresponding _Dispose() should be invoked.
            //
            // It is for defect http://adsk-oss.myjetbrains.com/youtrack/issue/MAGN-5353
            var added = new List<Subtree>();

            var guid1 = Guid.NewGuid();
            var code1 = @"import(""FFITarget.dll""); x = DisposeTracer(); DisposeTracer.DisposeCount = 0;";
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, code1));

            var guid2 = Guid.NewGuid();
            var code2 = "y = DisposeTracer.DisposeCount;";
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, code2));

            // Verify that UpateCount is only called once
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("y", 0);

            // Modify CBN2 
            Subtree subtree = new Subtree(new List<AssociativeNode>{}, guid1);
            List<Subtree> deleted = new List<Subtree>();
            deleted.Add(subtree);

            var guid3 = Guid.NewGuid();
            var code3 = "__GC();z = DisposeTracer.DisposeCount;";
            syncData = new GraphSyncData(deleted, new List<Subtree> { ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, code3)}, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("z", 1);
        }

        [Test]
        public void TestAssociativeupdateWithinFunction01()
        {
            // Test that there are no warnings because the unbound variable is resolved downstream
            string code =
            @"
def f()
{
	a = 1;
	b = a;
	a = 10;
	return = b;
}
x = f();
            ";

            Guid guid = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid, code));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            AssertValue("x", 10);
        }

        [Test]
        public void TestReExecuteScopeIf01()
        {
            List<string> codes = new List<string>() 
            {

@"
a = false;
",

 @"
a = true;
",

@"

d = [Imperative]
{
    if(a)
    {
        return = [Associative]
        {
            e = true;
            return = e;

        }
    }
    else
    {
        return = [Associative]
        {
            f = false;
            return = f;

        }
    }
}
"
            };

            List<Subtree> added = new List<Subtree>();
            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();

            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[2]));

            // Execute All
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            // Modify 'a 'to true
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Modify 'a 'to false
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

        }

        [Test]
        public void TestFalseCyclicExecution01()
        {
            List<string> codes = new List<string>() 
            {
@"import(""DesignScriptBuiltin.dll"");
i = [1]; 
j = i[0];
"
,

@"
j = 999;
i = [];
i[0] = j;
"
,
@"
i = [100]; 
j = i[0];
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("j", 1);

            // Modify guid3
            // Disconnect input
            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("j", 999);

            // Modify guid3
            // Reconnect input
            modified = new List<Subtree>();
            subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[2]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("j", 100);
        }

        [Test]
        public void TestFalseCyclicExecution02()
        {
            List<string> codes = new List<string>() 
            {
@"import(""DesignScriptBuiltin.dll"");
i = [1,2]; 
j = i[0];
k = i[1];
"
,

@"
j = 999;
k = 999;
i = [];
i[0] = j;
i[1] = k;
"
,
@"
i = [10,20]; 
j = i[0];
k = i[1];
"
            };

            Guid guid1 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("j", 1);
            AssertValue("k", 2);

            // Modify guid3
            // Disconnect input
            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[1]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("j", 999);
            AssertValue("k", 999);

            // Modify guid3
            // Reconnect input
            modified = new List<Subtree>();
            subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[2]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("j", 10);
            AssertValue("k", 20);
        }

        [Test]
        public void TestMAGN5477()
        {
            List<string> codes = new List<string>() 
            {
@"
import(""DesignScriptBuiltin.dll"");
import(""FunctionObject.ds"");
def foosa: var[]..[](a1 : var[]..[], a2 : var[]..[])
{
    p = a2;
    q = a1;
    r = {""b"" : q, ""a"" : p};
    return = r;
}
"
,

@"
x = 1;
y = 2;
z = 3;
"

, 

@"
i = foosa(x, y);
j = i[""b""];
k = i[""a""];
"
,

@"
partialVar = Function(foosa, 2, [0], [x, null], true);
j = Function(__ComposeBuffered, 3, [0, 1], [[Function(__GetOutput, 2, [1], [null, ""b""], true), partialVar], 1, null], true);
i_out1 = Function(__ComposeBuffered, 3, [0, 1], [[Function(__GetOutput, 2, [1], [null, ""a""], true), partialVar], 1, null], true);
i = [];
i[""b""] = j;
i[""a""] = k;
"
,
@"
i = foosa(x, z);
j = i[""b""];
k = i[""a""];
"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));
            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);
            AssertValue("j", 1);
            AssertValue("k", 2);

            // Modify guid3
            // Disconnect input
            List<Subtree> modified = new List<Subtree>();
            Subtree subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[3]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Modify guid3
            // Reconnect input
            modified = new List<Subtree>();
            subtree = ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[4]);
            modified.Add(subtree);
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);
            AssertValue("j", 1);
            AssertValue("k", 3);
        }

        [Test]
        public void CrashOnUndoDelFuncDef()
        {
            List<string> codes = new List<string>()
            {
                @"
                    def foo(a, b)
                    {
	                    return [Imperative]
	                    {
		                    list = a..b;
		                    x = [];
		                    count = 0;
		                    for(i in list)
		                    {
			                    x[count] = i;
			                    count = count+1;
		                    }
		                    return x;
	                    }
                    };      
                ",
                @"
                    x = false;
                    l1 = foo(1, 10);
                    l2 = foo(10, 20);
                    [Imperative]
                    {
	                    if(x==true)
	                    {
		                    return l1;
	                    }
	                    else
	                    {
		                    return l2;
	                    }
                    };      
                "
            };

            Guid guidFuncDef = Guid.NewGuid();
            Guid guidOther = Guid.NewGuid();

            List<Subtree> added = new List<Subtree>();
            added.Add(TestFrameWork.CreateSubTreeFromCode(guidFuncDef, codes[0]));
            added.Add(TestFrameWork.CreateSubTreeFromCode(guidOther, codes[1]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);

            List<Subtree> removed = new List<Subtree>();
            removed.Add(TestFrameWork.CreateSubTreeFromCode(guidFuncDef, codes[0]));
  
            syncData = new GraphSyncData(removed, null, null);
            Assert.DoesNotThrow(() =>
            {
                liveRunner.UpdateGraph(syncData);
            });

            List<Subtree> undoRemove = new List<Subtree>();
            undoRemove.Add(TestFrameWork.CreateSubTreeFromCode(guidFuncDef, codes[0]));

            syncData = new GraphSyncData(null, undoRemove, null);
            Assert.DoesNotThrow(() =>
            {
                liveRunner.UpdateGraph(syncData);
            });
        }

        [Test]
        public void RegressMAGN7759()
        {
            // Tracked in: http://adsk-oss.myjetbrains.com/youtrack/issue/MAGN-7759

            // Simulate behavior in MAGN-7759
            List<string> codes = new List<string>() 
            {
                
// =================Run 1===============
// guid1
@"
import(""FFITarget.dll"");
",

// Add code 
// guid2
@"
y = 2;          
",
// guid3
@"
s = 0;
",
// guid4
@"
rad = s;
x = 1 / rad;
",
// guid5
@"
pt = DummyPoint.ByCoordinates(x, y, 0);
",
 
 
// =================Run 2===============
// Modify from y from 2 to 3
// The UI sends Point.ByCoordinates twice

// guid5 
@"
pt = DummyPoint.ByCoordinates(x, 0, 0);
",
 
// =================Run 3===============
// guid2
@"
y = 3;
",

// guid5
@" 
pt = DummyPoint.ByCoordinates(x, y, 0);
",

 
// =================Run 4===============
// Update the input from 0 to 1
// guid3
@" 
s = 1;
"
            };

            Guid guid1 = System.Guid.NewGuid();
            Guid guid2 = System.Guid.NewGuid();
            Guid guid3 = System.Guid.NewGuid();
            Guid guid4 = System.Guid.NewGuid();
            Guid guid5 = System.Guid.NewGuid();

            // Run 1
            List<Subtree> added = new List<Subtree>();
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid1, codes[0]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[1]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[2]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid4, codes[3]));
            added.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid5, codes[4]));

            var syncData = new GraphSyncData(null, added, null);
            liveRunner.UpdateGraph(syncData);


            // Modfiy 2 to 3
            // Run 2
            List<Subtree> modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid5, codes[5]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // Run 3
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid2, codes[6]));
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid5, codes[7]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);


            // Run 4
            modified = new List<Subtree>();
            modified.Add(ProtoTestFx.TD.TestFrameWork.CreateSubTreeFromCode(guid3, codes[8]));
            syncData = new GraphSyncData(null, null, modified);
            liveRunner.UpdateGraph(syncData);

            // There should be no warnings
            Assert.AreEqual(0, liveRunner.RuntimeCore.RuntimeStatus.WarningCount);
        }

        /// <summary>
        /// Regression test for DYN-5128.
        /// When an upstream node is structurally modified (e.g. a wire reconnect), downstream
        /// nodes that are included in the update with unchanged ASTs must receive new, higher PCs
        /// so that the runtime executes them after the upstream node. Without the fix, unchanged
        /// downstream nodes kept their original lower PCs and ran before the upstream, consuming
        /// stale output and executing a second time after the upstream completed.
        /// </summary>
        [Test]
        [Category("UnitTests")]
        public void WhenUpstreamNodeReconnectedThenDownstreamNodesReceiveUpdatedValues()
        {
            // Arrange: three nodes in a chain A -> B -> C
            var guidA = Guid.NewGuid();
            var guidB = Guid.NewGuid();
            var guidC = Guid.NewGuid();

            var addedA = TestFrameWork.CreateSubTreeFromCode(guidA, "a = 1;");
            addedA.DeltaComputation = true;
            var addedB = TestFrameWork.CreateSubTreeFromCode(guidB, "b = a + 10;");
            addedB.DeltaComputation = true;
            var addedC = TestFrameWork.CreateSubTreeFromCode(guidC, "c = b + 100;");
            addedC.DeltaComputation = true;

            liveRunner.UpdateGraph(new GraphSyncData(null, new List<Subtree> { addedA, addedB, addedC }, null));

            AssertValue("a", 1);
            AssertValue("b", 11);
            AssertValue("c", 111);

            // Act: simulate reconnect — A changes structurally; B and C are included with their
            // unchanged ASTs in topological order, as AstBuilder now does after the DYN-5128 fix.
            // Reuse the same AstNodes object references from the initial add so that
            // BinaryExpressionNode.Equals returns true in GetModifiedNodes, leaving modifiedASTList
            // empty for B and C. The LiveRunner force-recompile path then gives B and C new PCs
            // higher than A's new PC so the runtime executes them in the correct topological order.
            var modA = TestFrameWork.CreateSubTreeFromCode(guidA, "a = 2;");
            modA.DeltaComputation = true;
            var modB = new Subtree(addedB.AstNodes, guidB) { DeltaComputation = true };
            var modC = new Subtree(addedC.AstNodes, guidC) { DeltaComputation = true };

            liveRunner.UpdateGraph(new GraphSyncData(null, null,
                new List<Subtree> { modA, modB, modC }));

            // Assert values: B and C must reflect A's new value, not the stale one.
            AssertValue("a", 2);
            AssertValue("b", 12);
            AssertValue("c", 112);

            // Assert PC ordering: after the reconnect the active graph nodes for A, B, C must
            // be ordered A.startpc < B.startpc < C.startpc.  If the fix regresses, B and C keep
            // their original low PCs (below A's new PC) and the runtime executes them before A,
            // causing double execution.
            var graphNodes = runtimeCore.DSExecutable.instrStreamList[0].dependencyGraph.GraphList;

            // OriginalAstID == 0 identifies auto-generated infrastructure nodes (null-assignments,
            // dependency tracking stubs). All user-expression graph nodes have OriginalAstID > 0
            // because BinaryExpressionNode constructors always set OriginalAstID = ID and
            // Node.ID = ++sID (starts at 1). Exclude them so PC ordering reflects only the
            // actual expression evaluation nodes for A, B, and C.
            int pcA = graphNodes.Where(n => n.guid == guidA && n.isActive && n.OriginalAstID != 0).Min(n => n.updateBlock.startpc);
            int pcB = graphNodes.Where(n => n.guid == guidB && n.isActive && n.OriginalAstID != 0).Min(n => n.updateBlock.startpc);
            int pcC = graphNodes.Where(n => n.guid == guidC && n.isActive && n.OriginalAstID != 0).Min(n => n.updateBlock.startpc);

            Assert.Less(pcA, pcB, "Node A must have a lower PC than node B");
            Assert.Less(pcB, pcC, "Node B must have a lower PC than node C");
        }


        #region DYN-10740

        /// <summary>
        /// DYN-10740 diagnostic helper.
        ///
        /// The reported crash surfaced as the "Unhandled exception in Dynamo engine" dialog with a
        /// blank message, followed by only three stack frames: LiveRunner.SynchronizeInternal,
        /// UpdateGraphAsyncTask.HandleTaskExecutionCore and AsyncTask.Execute.
        ///
        /// GenericTaskDialog renders Exception.Message, a blank line, then Exception.StackTrace, so the
        /// blank first line in the reported screenshot meant Message was empty. At the time the only
        /// exception ProtoCore constructed with an empty message was CompilerInternalException, thrown
        /// by the single-argument Validity.Assert(bool) overload, which is how the failure was traced
        /// to ProtoCore. Validity.Assert now composes a message naming the condition, member, file and
        /// line, so that empty-message signature no longer applies - the message reported below
        /// identifies the broken invariant directly.
        /// </summary>
        private void AssertGraphUpdateDoesNotFailInternally(Action updateGraph, string scenario)
        {
            try
            {
                updateGraph();
            }
            catch (Exception exception)
            {
                Assert.Fail(
                    scenario + " threw " + exception.GetType().Name + " out of LiveRunner.UpdateGraph."
                    + Environment.NewLine + "Message: \"" + exception.Message + "\""
                    + Environment.NewLine
                    + "A CompilerInternalException here is a Validity.Assert failure inside ProtoCore, "
                    + "the DYN-10740 failure mode; its message names the invariant that broke."
                    + Environment.NewLine + "StackTrace:" + Environment.NewLine + exception.StackTrace);
            }
        }

        /// <summary>
        /// DYN-10740 theory 1: SynchronizeInternal ends by calling
        /// GetGraphNodesAtScope(kInvalidPC, kInvalidPC) and calling RemoveAll on the result, guarded
        /// only by CodeBlockList.Any(). GetGraphNodesAtScope returns null when the global scope has no
        /// entry in graphNodeMap, and every other call site in the codebase null-checks it. A subtree
        /// containing only a function definition produces a code block without global-scope graph
        /// nodes, so a following sync exercises that unguarded path.
        /// </summary>
        [Test]
        [Category("UnitTests")]
        public void WhenSubtreeDefinesOnlyAFunctionThenFollowingSyncDoesNotFailInternally()
        {
            var guidFunc = Guid.NewGuid();
            var addedFunc = TestFrameWork.CreateSubTreeFromCode(guidFunc, "def dyn10740(){return = 1;}");

            AssertGraphUpdateDoesNotFailInternally(
                () => liveRunner.UpdateGraph(new GraphSyncData(null, new List<Subtree> { addedFunc }, null)),
                "Adding a function-definition-only subtree");

            // Re-send the same subtree unchanged. Nothing needs recompiling, so the delta AST list is
            // empty and SynchronizeInternal skips compilation but still runs the tail bookkeeping.
            var modifiedFunc = new Subtree(addedFunc.AstNodes, guidFunc);

            AssertGraphUpdateDoesNotFailInternally(
                () => liveRunner.UpdateGraph(new GraphSyncData(null, null, new List<Subtree> { modifiedFunc })),
                "Re-sending an unchanged function-definition-only subtree");
        }

        /// <summary>
        /// DYN-10740 theory 2: ChangeSetApplier.ApplyChangeSetForceExecute asserts that
        /// MarkGraphNodesDirtyAtGlobalScope found a graph node for the force-executed ASTs, and that
        /// helper only matches nodes whose isActive is true. ChangeSetApplier.Apply processes the
        /// deleted set before the force-execute set, so deleting a subtree and force-executing it in
        /// the same sync deactivates the graph nodes the assert then requires to be present.
        /// </summary>
        [Test]
        [Category("UnitTests")]
        public void WhenSubtreeIsDeletedAndForceExecutedInSameSyncThenEngineDoesNotFailInternally()
        {
            var guidA = Guid.NewGuid();
            var addedA = TestFrameWork.CreateSubTreeFromCode(guidA, "dyn10740a = 1;");

            liveRunner.UpdateGraph(new GraphSyncData(null, new List<Subtree> { addedA }, null));
            AssertValue("dyn10740a", 1);

            // The same subtree arrives as deleted and as a force-executed modification in one sync.
            var deletedA = new Subtree(addedA.AstNodes, guidA);
            var forceExecutedA = new Subtree(addedA.AstNodes, guidA) { ForceExecution = true };

            AssertGraphUpdateDoesNotFailInternally(
                () => liveRunner.UpdateGraph(new GraphSyncData(
                    new List<Subtree> { deletedA },
                    null,
                    new List<Subtree> { forceExecutedA })),
                "Deleting and force-executing the same subtree in one sync");
        }

        /// <summary>
        /// DYN-10740 theory 3: the DYN-5128 fix (nodes executing twice after wire reconnect) added a
        /// force-recompile path that deactivates a subtree's cached graph nodes and injects stamped
        /// clones. SetValueForModifiedNodes then asserts the graph node it finds has a valid startpc.
        /// Combining that recompile path with a deletion in the same sync exercises both at once.
        /// </summary>
        [Test]
        [Category("UnitTests")]
        public void WhenUpstreamIsModifiedAndAnotherSubtreeDeletedThenEngineDoesNotFailInternally()
        {
            var guidA = Guid.NewGuid();
            var guidB = Guid.NewGuid();
            var guidC = Guid.NewGuid();
            var guidD = Guid.NewGuid();

            var addedA = TestFrameWork.CreateSubTreeFromCode(guidA, "dyn10740a = 1;");
            var addedB = TestFrameWork.CreateSubTreeFromCode(guidB, "dyn10740b = dyn10740a + 10;");
            var addedC = TestFrameWork.CreateSubTreeFromCode(guidC, "dyn10740c = dyn10740b + 100;");
            var addedD = TestFrameWork.CreateSubTreeFromCode(guidD, "dyn10740d = 5;");

            liveRunner.UpdateGraph(new GraphSyncData(null,
                new List<Subtree> { addedA, addedB, addedC, addedD }, null));
            AssertValue("dyn10740c", 111);

            // A changes structurally; B and C are re-sent unchanged, reusing the same AstNodes
            // references so they compare equal and take the DYN-5128 force-recompile path. D is
            // deleted in the same sync.
            var modifiedA = TestFrameWork.CreateSubTreeFromCode(guidA, "dyn10740a = 2;");
            var unchangedB = new Subtree(addedB.AstNodes, guidB);
            var unchangedC = new Subtree(addedC.AstNodes, guidC);
            var deletedD = new Subtree(addedD.AstNodes, guidD);

            AssertGraphUpdateDoesNotFailInternally(
                () => liveRunner.UpdateGraph(new GraphSyncData(
                    new List<Subtree> { deletedD },
                    null,
                    new List<Subtree> { modifiedA, unchangedB, unchangedC })),
                "Structurally modifying an upstream subtree while deleting another");

            AssertValue("dyn10740b", 12);
            AssertValue("dyn10740c", 112);
        }

        /// <summary>
        /// DYN-10740 theory 4, the closest analogue to the reported repro. Asking the Assistant to
        /// arrange the nodes so they do not overlap changes only node positions, so every node is
        /// re-sent as a modified subtree while nothing has semantically changed. Code block nodes
        /// arrive with DeltaComputation set to false (see EngineController.VerifyGraphSyncData), which
        /// routes them past the delta-computation branch the other subtrees take. The graph shape
        /// mirrors the attached Home.dyn: literal-list code blocks feeding a downstream chain.
        /// </summary>
        [Test]
        [Category("UnitTests")]
        public void WhenEverySubtreeIsResentUnchangedThenEngineDoesNotFailInternally()
        {
            var guidCoords = Guid.NewGuid();
            var guidNames = Guid.NewGuid();
            var guidOffset = Guid.NewGuid();
            var guidResult = Guid.NewGuid();

            // Code block subtrees, as produced by the Assistant when it writes literal lists.
            var addedCoords = TestFrameWork.CreateSubTreeFromCode(guidCoords,
                "dyn10740xs = [11.57, -7.69, 14.52, 6.63];");
            addedCoords.DeltaComputation = false;
            var addedNames = TestFrameWork.CreateSubTreeFromCode(guidNames,
                "dyn10740names = [\"Bedroom 1\", \"Closet\", \"Bathroom 1\", \"Bedroom 2\"];");
            addedNames.DeltaComputation = false;

            // Downstream consumers, as produced by regular nodes.
            var addedOffset = TestFrameWork.CreateSubTreeFromCode(guidOffset, "dyn10740pts = dyn10740xs + 1;");
            var addedResult = TestFrameWork.CreateSubTreeFromCode(guidResult, "dyn10740out = dyn10740names;");

            liveRunner.UpdateGraph(new GraphSyncData(null,
                new List<Subtree> { addedCoords, addedNames, addedOffset, addedResult }, null));

            // Re-send every subtree as modified with identical ASTs, which is a layout-only change.
            var resentCoords = new Subtree(addedCoords.AstNodes, guidCoords) { DeltaComputation = false };
            var resentNames = new Subtree(addedNames.AstNodes, guidNames) { DeltaComputation = false };
            var resentOffset = new Subtree(addedOffset.AstNodes, guidOffset);
            var resentResult = new Subtree(addedResult.AstNodes, guidResult);

            AssertGraphUpdateDoesNotFailInternally(
                () => liveRunner.UpdateGraph(new GraphSyncData(null, null,
                    new List<Subtree> { resentCoords, resentNames, resentOffset, resentResult })),
                "Re-sending every subtree unchanged, as a layout-only update does");
        }

        /// <summary>
        /// DYN-10740 theory 5: as above, but the Assistant also prunes a node while relaying out the
        /// graph, so one subtree is deleted in the same sync that re-sends the rest unchanged. This
        /// combines the redefinition bookkeeping at the end of SynchronizeInternal with the deletion
        /// path in ChangeSetApplier.
        /// </summary>
        [Test]
        [Category("UnitTests")]
        public void WhenGraphIsResentUnchangedWhileOneSubtreeIsDeletedThenEngineDoesNotFailInternally()
        {
            var guidCoords = Guid.NewGuid();
            var guidOffset = Guid.NewGuid();
            var guidSpare = Guid.NewGuid();

            var addedCoords = TestFrameWork.CreateSubTreeFromCode(guidCoords, "dyn10740xs = [1, 2, 3];");
            addedCoords.DeltaComputation = false;
            var addedOffset = TestFrameWork.CreateSubTreeFromCode(guidOffset, "dyn10740pts = dyn10740xs + 1;");
            var addedSpare = TestFrameWork.CreateSubTreeFromCode(guidSpare, "dyn10740spare = dyn10740xs;");

            liveRunner.UpdateGraph(new GraphSyncData(null,
                new List<Subtree> { addedCoords, addedOffset, addedSpare }, null));

            var resentCoords = new Subtree(addedCoords.AstNodes, guidCoords) { DeltaComputation = false };
            var resentOffset = new Subtree(addedOffset.AstNodes, guidOffset);
            var deletedSpare = new Subtree(addedSpare.AstNodes, guidSpare);

            AssertGraphUpdateDoesNotFailInternally(
                () => liveRunner.UpdateGraph(new GraphSyncData(
                    new List<Subtree> { deletedSpare },
                    null,
                    new List<Subtree> { resentCoords, resentOffset })),
                "Re-sending the graph unchanged while deleting one subtree");
        }


        /// <summary>
        /// DYN-10740 theory 6, the mechanism the first five tests all missed. ChangeSetApplier.Apply
        /// runs its phases in a fixed order: Deleted, then Modified, then ForceExecute. The Modified
        /// phase deactivates every graph node listed in RemovedBinaryNodesFromModification, and the
        /// ForceExecute phase then asserts it can still find an *active* graph node for each AST in
        /// ForceExecuteASTList. Any AST that lands in both lists therefore guarantees the assert fires.
        ///
        /// The DYN-5128 force-recompile block puts a subtree's cached binary nodes into the first list
        /// when the subtree is non-input, structurally unchanged, and some *other* non-input subtree
        /// did change. UpdateCachedASTList independently puts the same cached objects into the second
        /// list whenever the subtree carries ForceExecution. Unlike the older path, which guards with
        /// "else if (!st.ForceExecution)", the DYN-5128 block has no ForceExecution check - so both
        /// lists end up holding the same object references.
        ///
        /// A slider cannot expose this because sliders are input nodes and are excluded by the
        /// block's !IsInput test. It needs a *non-input* node that force-executes, which is why the
        /// reported graph (no slider) could hit it and ordinary test graphs do not.
        /// </summary>
        [Test]
        [Category("UnitTests")]
        public void WhenUnchangedForceExecutedNonInputSubtreeAccompaniesStructuralChangeThenEngineDoesNotFailInternally()
        {
            var guidA = Guid.NewGuid();
            var guidF = Guid.NewGuid();

            var addedA = TestFrameWork.CreateSubTreeFromCode(guidA, "dyn10740a = 1;");
            var addedF = TestFrameWork.CreateSubTreeFromCode(guidF, "dyn10740f = dyn10740a + 1;");

            liveRunner.UpdateGraph(new GraphSyncData(null,
                new List<Subtree> { addedA, addedF }, null));
            AssertValue("dyn10740f", 2);

            // A changes structurally, so anyNonInputActuallyModified is true. F is re-sent with the
            // very same AstNodes reference, so it compares unchanged, and it force-executes. Subtree
            // defaults IsInput to false, which is the non-input case the DYN-5128 block fails to guard.
            var modifiedA = TestFrameWork.CreateSubTreeFromCode(guidA, "dyn10740a = 2;");
            var forceExecutedF = new Subtree(addedF.AstNodes, guidF) { ForceExecution = true };

            AssertGraphUpdateDoesNotFailInternally(
                () => liveRunner.UpdateGraph(new GraphSyncData(null, null,
                    new List<Subtree> { modifiedA, forceExecutedF })),
                "Force-executing an unchanged non-input subtree alongside a structural change");

            AssertValue("dyn10740f", 3);
        }

        #endregion

        #region DYN-11168: statement-order recompile and dependency ordering

        /// <summary>
        /// Parses code into a subtree's statements and stamps them with the subtree's guid, as
        /// GetDeltaAstListAdded does, so OrderSubtreesByDependency can tell the subtrees apart.
        /// </summary>
        private static List<AssociativeNode> SubtreeStatements(Guid guid, string code)
        {
            var nodes = TestFrameWork.CreateSubTreeFromCode(guid, code).AstNodes;
            foreach (var bnode in nodes.OfType<BinaryExpressionNode>())
            {
                bnode.guid = guid;
            }
            return nodes;
        }

        /// <summary>
        /// The guids of the subtrees in an ordered delta list, one per run of consecutive statements.
        /// </summary>
        private static List<Guid> SubtreeOrder(IEnumerable<AssociativeNode> ordered)
        {
            var order = new List<Guid>();
            foreach (var bnode in ordered.OfType<BinaryExpressionNode>())
            {
                if (order.Count == 0 || order[order.Count - 1] != bnode.guid)
                {
                    order.Add(bnode.guid);
                }
            }
            return order;
        }

        [Test]
        [Category("UnitTests")]
        public void OrderSubtreesByDependency_SubtreesDefiningTheSameVariableKeepTheirOrder()
        {
            // P and Q both define x, and P must move after S because it reads s. Without a write-after-
            // write dependency, Q would stay ahead of P and the last definition of x would change.
            var guidP = Guid.NewGuid();
            var guidQ = Guid.NewGuid();
            var guidS = Guid.NewGuid();
            var delta = SubtreeStatements(guidP, "x = s;")
                .Concat(SubtreeStatements(guidQ, "x = 2;"))
                .Concat(SubtreeStatements(guidS, "s = 1;"))
                .ToList();

            var ordered = ChangeSetComputer.OrderSubtreesByDependency(delta);

            Assert.AreEqual(new List<Guid> { guidS, guidP, guidQ }, SubtreeOrder(ordered));
            Assert.AreEqual(delta.Count, ordered.Count);
        }

        [Test]
        [Category("UnitTests")]
        public void OrderSubtreesByDependency_ReadInsideAFunctionBodyCountsAsARead()
        {
            // A's function reads src, which B defines, so A must come after B.
            var guidA = Guid.NewGuid();
            var guidB = Guid.NewGuid();
            var delta = SubtreeStatements(guidA, "fa = 0; def readsSrc() { return = src; }")
                .Concat(SubtreeStatements(guidB, "src = 1;"))
                .ToList();
            Assert.IsTrue(delta.OfType<FunctionDefinitionNode>().Any(), "the test needs a function definition");

            var ordered = ChangeSetComputer.OrderSubtreesByDependency(delta);

            Assert.AreEqual(new List<Guid> { guidB, guidA }, SubtreeOrder(ordered));
            Assert.AreEqual(delta.Count, ordered.Count);
            // The function definition stays with its subtree.
            Assert.IsInstanceOf<FunctionDefinitionNode>(ordered[ordered.Count - 1]);
        }

        [Test]
        [Category("UnitTests")]
        public void OrderSubtreesByDependency_CycleKeepsTheOriginalOrderOfTheSubtreesInIt()
        {
            // A and B read each other. C depends on nothing, so it goes first; A and B keep their order.
            var guidA = Guid.NewGuid();
            var guidB = Guid.NewGuid();
            var guidC = Guid.NewGuid();
            var delta = SubtreeStatements(guidA, "ca = cb;")
                .Concat(SubtreeStatements(guidB, "cb = ca;"))
                .Concat(SubtreeStatements(guidC, "cc = 1;"))
                .ToList();

            var ordered = ChangeSetComputer.OrderSubtreesByDependency(delta);

            Assert.AreEqual(new List<Guid> { guidC, guidA, guidB }, SubtreeOrder(ordered));
        }

        [Test]
        [Category("UnitTests")]
        public void OrderSubtreesByDependency_LongReversedChainIsFullyReordered()
        {
            // Subtree i reads what subtree i + 1 defines, so the whole list must be reversed. Also a
            // smoke test for the size of the first profiled run of a large graph.
            const int count = 3000;
            var guids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();
            var delta = new List<AssociativeNode>();
            for (int i = 0; i < count; i++)
            {
                var code = i < count - 1 ? $"chain{i} = chain{i + 1};" : $"chain{i} = 0;";
                delta.AddRange(SubtreeStatements(guids[i], code));
            }

            var ordered = ChangeSetComputer.OrderSubtreesByDependency(delta);

            guids.Reverse();
            Assert.AreEqual(guids, SubtreeOrder(ordered));
        }

        [Test]
        [Category("UnitTests")]
        public void ForceExecutedSubtreeWithIdenticalStatements_EachStatementExecutesOnce()
        {
            // A force-executed subtree gains a statement ahead of two identical statements, so it is
            // recompiled in statement order. Each identical statement must map to its own cached graph
            // node; otherwise one stays active next to its recompiled clone.
            var guid = Guid.NewGuid();
            const string counterCall = "dupa = FFITarget.ProfilingCounter.Increment();";
            var statements = TestFrameWork.CreateSubTreeFromCode(guid, counterCall + counterCall).AstNodes;
            Assert.AreEqual(2, statements.Count);

            int before = FFITarget.ProfilingCounter.Count;
            liveRunner.UpdateGraph(new GraphSyncData(null,
                new List<Subtree> { new Subtree(new List<AssociativeNode>(statements), guid) }, null));
            int executionsPerRun = FFITarget.ProfilingCounter.Count - before;
            Assert.Greater(executionsPerRun, 0, "the first sync should execute the subtree");

            var withNewFirstStatement = TestFrameWork.CreateSubTreeFromCode(guid, "dupfirst = 0;").AstNodes
                .Concat(statements).ToList();
            before = FFITarget.ProfilingCounter.Count;
            liveRunner.UpdateGraph(new GraphSyncData(null, null,
                new List<Subtree> { new Subtree(withNewFirstStatement, guid) { ForceExecution = true } }));
            Assert.AreEqual(executionsPerRun, FFITarget.ProfilingCounter.Count - before,
                "the statement-order recompile should execute each statement once");
            AssertValue("dupfirst", 0);

            // A later force execution of the unchanged subtree still executes each statement once.
            before = FFITarget.ProfilingCounter.Count;
            liveRunner.UpdateGraph(new GraphSyncData(null, null,
                new List<Subtree> { new Subtree(withNewFirstStatement, guid) { ForceExecution = true } }));
            Assert.AreEqual(executionsPerRun, FFITarget.ProfilingCounter.Count - before,
                "a later force execution should execute each statement once");
        }

        #endregion

        #region DYN-11176: profiling markers must not renumber a node's callsites

        // The "_Instance" callsite IDs the VM has cached for a subtree. Trace data (element binding)
        // is keyed by these, so a node whose IDs change loses its trace data.
        private List<string> InstanceCallsiteIds(Guid guid)
        {
            return runtimeCore.RuntimeData.CallsiteCache.Keys
                .Where(k => k.Contains("_" + Constants.kInstance) && k.EndsWith(guid.ToString()))
                .OrderBy(k => k)
                .ToList();
        }

        /// <summary>
        /// Syncs a subtree with one call, then force-executes it with a statement added ahead of the
        /// call, which recompiles the whole subtree in statement order (DYN-11168). Returns the
        /// subtree's "_Instance" callsite IDs before and after.
        /// </summary>
        private (List<string> before, List<string> after) CallsiteIdsAroundAStatementAddedAhead(bool flagAsProfilingMarker)
        {
            var guid = Guid.NewGuid();
            var body = TestFrameWork.CreateSubTreeFromCode(guid, "mkbody = FFITarget.ProfilingCounter.Increment();").AstNodes;
            liveRunner.UpdateGraph(new GraphSyncData(null,
                new List<Subtree> { new Subtree(new List<AssociativeNode>(body), guid) }, null));
            var before = InstanceCallsiteIds(guid);

            var ahead = TestFrameWork.CreateSubTreeFromCode(guid, "mkbegin = FFITarget.ProfilingCounter.Increment();").AstNodes;
            foreach (var bnode in ahead.OfType<BinaryExpressionNode>())
            {
                bnode.IsProfilingMarker = flagAsProfilingMarker;
            }
            liveRunner.UpdateGraph(new GraphSyncData(null, null,
                new List<Subtree> { new Subtree(ahead.Concat(body).ToList(), guid) { ForceExecution = true } }));
            return (before, InstanceCallsiteIds(guid));
        }

        [Test]
        [Category("UnitTests")]
        public void ProfilingMarkerFlag_SurvivesClone()
        {
            // LiveRunner's force-recompile paths compile clones of cached statements.
            var marker = (BinaryExpressionNode)TestFrameWork.CreateSubTreeFromCode(Guid.NewGuid(), "m = 1;").AstNodes.Single();
            marker.IsProfilingMarker = true;
            var plain = (BinaryExpressionNode)TestFrameWork.CreateSubTreeFromCode(Guid.NewGuid(), "p = 1;").AstNodes.Single();

            Assert.IsTrue(((BinaryExpressionNode)ProtoCore.Utils.NodeUtils.Clone(marker)).IsProfilingMarker);
            Assert.IsFalse(((BinaryExpressionNode)ProtoCore.Utils.NodeUtils.Clone(plain)).IsProfilingMarker);
        }

        [Test]
        [Category("UnitTests")]
        public void ProfilingMarkerAddedAhead_NodeCallKeepsItsCallsiteId()
        {
            var (before, after) = CallsiteIdsAroundAStatementAddedAhead(flagAsProfilingMarker: true);

            Assert.AreEqual(1, before.Count, "the first sync should create one callsite for the call");
            CollectionAssert.AreEqual(before, after,
                "a profiling marker added ahead must not renumber the node's own callsite");
        }

        [Test]
        [Category("UnitTests")]
        public void OrdinaryStatementAddedAhead_NodeCallIsRenumbered()
        {
            // Control: a statement that is not a marker still shares the counter, so the existing
            // numbering of ordinary code is unchanged by DYN-11176. It also shows the test above can fail.
            var (before, after) = CallsiteIdsAroundAStatementAddedAhead(flagAsProfilingMarker: false);

            Assert.AreEqual(1, before.Count);
            CollectionAssert.IsSubsetOf(before, after);
            Assert.AreEqual(2, after.Count, "the added call takes Instance0 and the existing call becomes Instance1");
        }

        /// <summary>
        /// Syncs a subtree with a statement ahead of a call, then force-executes it without that statement,
        /// as turning profiling off does. Returns how many active graph nodes assign the removed statement's
        /// variable before and after. With <paramref name="isInput"/> the subtree is synced the way
        /// EngineController syncs an input node such as a slider: IsInput set and a primitive body.
        /// </summary>
        private (int before, int after) ActiveGraphNodesForAStatementRemovedOnForceExecution(bool flagAsProfilingMarker, bool isInput = false)
        {
            var guid = Guid.NewGuid();
            var ahead = TestFrameWork.CreateSubTreeFromCode(guid, "mkbegin = FFITarget.ProfilingCounter.Increment();").AstNodes;
            foreach (var bnode in ahead.OfType<BinaryExpressionNode>())
            {
                bnode.IsProfilingMarker = flagAsProfilingMarker;
            }
            var bodyCode = isInput ? "mkbody = 5;" : "mkbody = FFITarget.ProfilingCounter.Increment();";
            var body = TestFrameWork.CreateSubTreeFromCode(guid, bodyCode).AstNodes;
            liveRunner.UpdateGraph(new GraphSyncData(null,
                new List<Subtree> { new Subtree(ahead.Concat(body).ToList(), guid) { IsInput = isInput } }, null));

            int CountActive() => runtimeCore.DSExecutable.instrStreamList[0].dependencyGraph.GraphList.Count(g =>
                g.guid == guid && g.isActive && g.updateNodeRefList.Any() &&
                g.updateNodeRefList[0].nodeList.Any() && g.updateNodeRefList[0].nodeList[0].symbol?.name == "mkbegin");
            var before = CountActive();

            var bodyOnly = TestFrameWork.CreateSubTreeFromCode(guid, bodyCode).AstNodes;
            liveRunner.UpdateGraph(new GraphSyncData(null, null,
                new List<Subtree> { new Subtree(bodyOnly, guid) { ForceExecution = true, IsInput = isInput } }));
            return (before, CountActive());
        }

        [Test]
        [Category("UnitTests")]
        public void ProfilingMarkerRemovedOnForceExecution_IsDeactivated()
        {
            // Turning profiling off force-executes each node without its markers. A marker left active keeps
            // running and can be the run's last statement, which prefixes the next run's callsite IDs.
            var (before, after) = ActiveGraphNodesForAStatementRemovedOnForceExecution(flagAsProfilingMarker: true);

            Assert.AreEqual(1, before, "the first sync should compile the marker");
            Assert.AreEqual(0, after, "removing the marker should deactivate its graph nodes");
        }

        [Test]
        [Category("UnitTests")]
        public void OrdinaryStatementRemovedOnForceExecution_IsDeactivated()
        {
            // A statement removed from a force-executed subtree must stop running, like one removed
            // from any other subtree (DYN-11208).
            var (before, after) = ActiveGraphNodesForAStatementRemovedOnForceExecution(flagAsProfilingMarker: false);

            Assert.AreEqual(1, before);
            Assert.AreEqual(0, after, "removing the statement should deactivate its graph nodes");
        }

        [Test]
        [Category("UnitTests")]
        public void OrdinaryStatementRemovedOnForceExecutionOfInputNode_StaysActive()
        {
            // Control: input nodes take a separate branch in UpdateCachedASTList that only deactivates
            // markers. It also shows the marker tests can fail.
            var (before, after) = ActiveGraphNodesForAStatementRemovedOnForceExecution(flagAsProfilingMarker: false, isInput: true);

            Assert.AreEqual(1, before);
            Assert.AreEqual(1, after);
        }

        [Test]
        [Category("UnitTests")]
        public void ProfilingMarkerRemovedOnForceExecutionOfInputNode_IsDeactivated()
        {
            // Input nodes such as sliders are synced with IsInput set, which takes a separate branch in
            // UpdateCachedASTList. Turning profiling off must deactivate their markers too.
            var (before, after) = ActiveGraphNodesForAStatementRemovedOnForceExecution(flagAsProfilingMarker: true, isInput: true);

            Assert.AreEqual(1, before, "the first sync should compile the marker");
            Assert.AreEqual(0, after, "removing the marker from an input node should deactivate its graph nodes");
        }

        #endregion

    }

}

