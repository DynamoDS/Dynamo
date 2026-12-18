using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using CoreNodeModels;
using CoreNodeModels.Input;
using Dynamo.Configuration;
using Dynamo.Graph;
using Dynamo.Graph.Connectors;
using Dynamo.Graph.Nodes;
using Dynamo.Graph.Nodes.CustomNodes;
using Dynamo.Graph.Nodes.ZeroTouch;
using Dynamo.Graph.Notes;
using Dynamo.Graph.Workspaces;
using Dynamo.Models;
using Dynamo.Selection;
using Dynamo.Tests.Loggings;
using NUnit.Framework;
using DynCmd = Dynamo.Models.DynamoModel;

namespace Dynamo.Tests
{
    internal class CoreTests : DynamoModelTestBase
    {
        protected override void GetLibrariesToPreload(List<string> libraries)
        {
            libraries.Add("VMDataBridge.dll");
            libraries.Add("DesignScriptBuiltin.dll");
            libraries.Add("DSCoreNodes.dll");
            base.GetLibrariesToPreload(libraries);
        }

        [Test]
        public void CanOpenGoodFile()
        {
            string openPath = Path.Combine(TestDirectory, @"core\multiplicationAndAdd\multiplicationAndAdd.dyn");
            OpenModel(openPath);

            Assert.AreEqual(5, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
        }

        [Test]
        [Category("UnitTests")]
        public void CanAddANodeByName()
        {
            var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            Assert.AreEqual(CurrentDynamoModel.CurrentWorkspace.Nodes.Count(), 1);
        }

        [Test]
        [Category("UnitTests")]
        public void CanReadPythonTemplateSetting()
        {
            // load the settings from XML file to DynamoModel
            string settingDirectory = Path.Combine(TestDirectory, "settings");
            var settingsFilePath = Path.Combine(settingDirectory, "DynamoSettings-invalidPaths.xml");
            var pyFile = @"C:\this_folder_doesn't_exist\PythonTemplate.py";

            // check files required for test exist
            Assert.IsTrue(File.Exists(settingsFilePath));

            // load the settings from file
            var settings = PreferenceSettings.Load(settingsFilePath);

            // check settings were read correctly
            Assert.IsFalse(settings == null);
            Assert.IsFalse(File.Exists(settings.PythonTemplateFilePath));
            Assert.IsFalse(File.Exists(pyFile));
            Assert.AreEqual(settings.PythonTemplateFilePath, pyFile);
        }

        [Test]
        [Category("UnitTests")]
        public void CanUpdatePythonTemplateSettings()
        {
            string settingDirectory = Path.Combine(TestDirectory, "settings");
            string settingsFilePath = Path.Combine(settingDirectory, "DynamoSettings-PythonTemplate-initial.xml");
            string changedSettingsFilePath = Path.Combine(settingDirectory, "DynamoSettings-PythonTemplate-changed.xml");
            string initialPyFilePath = Path.Combine(settingDirectory, @"PythonTemplate-initial.py");
            string changedPyFilePath = Path.Combine(settingDirectory, @"PythonTemplate-changed.py");
            string initialPyVerificationText = "# Unit tests Python template example";
            string updatedPyVerificationText = "# Changed Unit tests Python template example";
            string pyTemplate = "";
            string updatedPyTemplate = "";

            // Assert files required for test exist
            Assert.IsTrue(File.Exists(settingsFilePath));
            Assert.IsTrue(File.Exists(initialPyFilePath));
            Assert.IsTrue(File.Exists(changedPyFilePath));

            // load initial settings
            // Keep in mind the initial settings file for this test has only specified a filename, not a full path
            var settings = PreferenceSettings.Load(settingsFilePath);
            settings.PythonTemplateFilePath = Path.Combine(settingDirectory, settings.PythonTemplateFilePath);

            // Assert path in settings file and in test match
            Assert.AreEqual(settings.PythonTemplateFilePath, initialPyFilePath);

            // Propagate Python template specified in settings file to DynamoModel & read it from *.py file
            CurrentDynamoModel.PreferenceSettings.PythonTemplateFilePath = settings.PythonTemplateFilePath;
            pyTemplate = File.ReadAllText(CurrentDynamoModel.PreferenceSettings.PythonTemplateFilePath);

            // Assert the template actually reads and is not empty
            Assert.IsNotEmpty(pyTemplate);
            Assert.IsTrue(pyTemplate.StartsWith(initialPyVerificationText));

            // Assert the workspace has no nodes
            Assert.AreEqual(CurrentDynamoModel.CurrentWorkspace.Nodes.Count(), 0);

            // create a Python nodeModel & add node to workspace 
            var firstPyNodeModel = new PythonNodeModels.PythonNode();
            CurrentDynamoModel.ExecuteCommand(new DynCmd.CreateNodeCommand(firstPyNodeModel, 0, 0, true, false));
            var firstPyNode = CurrentDynamoModel.CurrentWorkspace.Nodes.Last() as PythonNodeModels.PythonNode;

            // Assert a new node has been added to workspace
            Assert.AreEqual(CurrentDynamoModel.CurrentWorkspace.Nodes.Count(), 1);

            // Assert both the new python nodeModel and workspace node have been 
            // initialised with the initial Python template
            Assert.AreEqual(firstPyNodeModel.Script, pyTemplate);
            Assert.AreEqual(firstPyNode.Script, pyTemplate);
            Assert.IsTrue(firstPyNodeModel.Script.StartsWith(initialPyVerificationText));
            Assert.IsTrue(firstPyNode.Script.StartsWith(initialPyVerificationText));

            // change Python template & save settings to XML file
            CurrentDynamoModel.PreferenceSettings.PythonTemplateFilePath = changedPyFilePath;
            CurrentDynamoModel.PreferenceSettings.Save(changedSettingsFilePath);

            // load updated settings
            // no need for combining paths here as we have already done so before saving
            settings = PreferenceSettings.Load(changedSettingsFilePath);

            // update the DynamoModel settings
            CurrentDynamoModel.PreferenceSettings.PythonTemplateFilePath = settings.PythonTemplateFilePath;
            updatedPyTemplate = File.ReadAllText(CurrentDynamoModel.PreferenceSettings.PythonTemplateFilePath);

            // Assert the updated template is applied and not empty
            Assert.AreEqual(
                CurrentDynamoModel.PreferenceSettings.PythonTemplateFilePath,
                changedPyFilePath
                );
            Assert.IsNotEmpty(updatedPyTemplate);
            Assert.IsTrue(updatedPyTemplate.StartsWith(updatedPyVerificationText));

            // create a Python nodeModel & add node to workspace 
            var secondPyNodeModel = new PythonNodeModels.PythonNode();
            CurrentDynamoModel.ExecuteCommand(new DynCmd.CreateNodeCommand(secondPyNodeModel, 100, 100, true, false));
            var secondPyNode = CurrentDynamoModel.CurrentWorkspace.Nodes.Last() as PythonNodeModels.PythonNode;

            // Assert a new node has been added to workspace
            Assert.AreEqual(CurrentDynamoModel.CurrentWorkspace.Nodes.Count(), 2);

            // Assert both the new python nodeModel and workspace node have been 
            // initialised with the updated Python template
            Assert.AreEqual(secondPyNodeModel.Script, updatedPyTemplate);
            Assert.AreEqual(secondPyNode.Script, updatedPyTemplate);
            Assert.IsTrue(secondPyNodeModel.Script.StartsWith(updatedPyVerificationText));
            Assert.IsTrue(secondPyNode.Script.StartsWith(updatedPyVerificationText));

        }

        [Test]
        [Category("UnitTests")]
        public void WorkspaceModelHasCorrectDependencies()
        {
            var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
            var ws = this.CurrentDynamoModel.CustomNodeManager.CreateCustomNode("someNode", "someCategory", "");
            var csid = (ws as CustomNodeWorkspaceModel).CustomNodeId;
            var customNode = this.CurrentDynamoModel.CustomNodeManager.CreateCustomNodeInstance(csid);

            Assert.AreEqual(0, CurrentDynamoModel.CurrentWorkspace.Dependencies.ToList().Count());

            CurrentDynamoModel.AddNodeToCurrentWorkspace(customNode, false);
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Dependencies.ToList().Count());
            //assert that we still only record one dep even though custom node is in graph twice.
            CurrentDynamoModel.AddNodeToCurrentWorkspace(customNode, false);
            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Dependencies.ToList().Count());

            //assert that guid we have stored is is the custom nodes functionID
            Assert.AreEqual(customNode.FunctionSignature, CurrentDynamoModel.CurrentWorkspace.Dependencies.First());

        }

        [Test]
        [Category("UnitTests")]
        public void CanAddANote()
        {
            // Create some test note data
            Guid id = Guid.NewGuid();
            CurrentDynamoModel.CurrentWorkspace.AddNote(false, 200, 200, "This is a test note", id);
            Assert.AreEqual(CurrentDynamoModel.CurrentWorkspace.Notes.Count(), 1);
        }

        [Test]
        [Category("UnitTests")]
        public void CanAddToSelectionAndNotThrowExceptionWhenPassedIncorrectType()
        {
            int numNodes = 100;

            // select all of them one by one
            for (int i = 0; i < numNodes; i++)
            {
                Assert.DoesNotThrow(() => CurrentDynamoModel.AddToSelection(null));
                Assert.DoesNotThrow(() => CurrentDynamoModel.AddToSelection(5));
                Assert.DoesNotThrow(() => CurrentDynamoModel.AddToSelection("noodle"));
                Assert.DoesNotThrow(() => CurrentDynamoModel.AddToSelection(new StringBuilder()));
            }
        }

        [Test]
        [Category("UnitTests")]
        public void CanAddToSelectionCommand()
        {
            int numNodes = 100;

            // create 100 nodes, and select them as you go
            for (int i = 0; i < numNodes; i++)
            {
                var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
                CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);

                Assert.AreEqual(i + 1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

                CurrentDynamoModel.AddToSelection(addNode);
                Assert.AreEqual(i + 1, DynamoSelection.Instance.Selection.Count);
            }
        }

        // Log

        [Test]
        [Category("UnitTests")]
        public void CanClearLog()
        {
            // Get the dynamo logger in non-test mode, as we write the logs
            // to dynamo console and to a file only in non-test mode. 

            DynamoLoggerTest dynamoLoggerTest = new DynamoLoggerTest();
            var logger = dynamoLoggerTest.GetDynamoLoggerWithTestModeFalse();

            Assert.AreNotEqual(0, logger.LogText.Length);

            logger.ClearLog();

            Assert.AreEqual(0, logger.LogText.Length);
        }

        // Clearworkspace

        [Test]
        [Category("UnitTests")]
        public void CanClearWorkspaceWithEmptyWorkspace()
        {
            CurrentDynamoModel.ClearCurrentWorkspace();
            Assert.AreEqual(0, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
        }

        [Test]
        [Category("UnitTests")]
        public void CanClearWorkspaceWithNodes()
        {
            Assert.AreEqual(0, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(new DoubleInput(), false);
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(new DoubleInput(), false);
            Assert.AreEqual(3, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            CurrentDynamoModel.ClearCurrentWorkspace();
            Assert.AreEqual(0, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
        }

        [Test]
        [Category("UnitTests"), Category("Slow")]
        public void CanAdd100NodesToClipboard()
        {
            int numNodes = 100;

            // create 100 nodes, and select them as you go
            for (int i = 0; i < numNodes; i++)
            {
                var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
                CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
                Assert.AreEqual(i + 1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

                CurrentDynamoModel.AddToSelection(CurrentDynamoModel.CurrentWorkspace.Nodes.Last());
                Assert.AreEqual(i + 1, DynamoSelection.Instance.Selection.Count);
            }

            CurrentDynamoModel.Copy();
            Assert.AreEqual(numNodes, CurrentDynamoModel.ClipBoard.Count);
        }

        [Test]
        [Category("UnitTests")]
        public void ValidateConnectionsDoesNotClearError()
        {
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(
                new CodeBlockNodeModel("30", 100.0, 100.0, CurrentDynamoModel.LibraryServices, CurrentDynamoModel.CurrentWorkspace.ElementResolver),
                false);

            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            // Make sure we have the number node created in active state.
            var codeBlockNode = CurrentDynamoModel.CurrentWorkspace.Nodes.First() as CodeBlockNodeModel;
            Assert.IsNotNull(codeBlockNode);
            Assert.AreEqual(ElementState.Active, codeBlockNode.State);

            // Entering an invalid value will cause it to be erroneous.
            var elementResolver = CurrentDynamoModel.CurrentWorkspace.ElementResolver;
            codeBlockNode.SetCodeContent("--", elementResolver); // Invalid numeric value.
            Assert.AreEqual(ElementState.Error, codeBlockNode.State);
            Assert.IsTrue(codeBlockNode.Infos.Any(x => x.State == ElementState.Error)); 

            // Ensure the number node is not selected now.
            Assert.AreEqual(false, codeBlockNode.IsSelected);

            // Try to select the node and make sure it is still erroneous.
            CurrentDynamoModel.AddToSelection(codeBlockNode);
            Assert.AreEqual(true, codeBlockNode.IsSelected);
            Assert.AreEqual(ElementState.Error, codeBlockNode.State);
            Assert.IsTrue(codeBlockNode.Infos.Any(x => x.State == ElementState.Error));

            // Deselect the node and ensure its error state isn't cleared.
            DynamoSelection.Instance.Selection.Remove(codeBlockNode);
            Assert.AreEqual(false, codeBlockNode.IsSelected);
            Assert.AreEqual(ElementState.Error, codeBlockNode.State);
            Assert.IsTrue(codeBlockNode.Infos.Any(x => x.State == ElementState.Error));

            // Update to valid numeric value, should cause the node to be active.
            codeBlockNode.SetCodeContent("1234;", elementResolver);
            Assert.AreEqual(ElementState.Active, codeBlockNode.State);
            Assert.IsTrue(codeBlockNode.Infos.Count == 0); // Error tooltip is gone.
        }

        [Test]
        [Category("UnitTests")]
        public void CanAdd1NodeToClipboardAndPaste()
        {
            int numNodes = 1;

            // create 100 nodes, and select them as you go
            for (int i = 0; i < numNodes; i++)
            {
                var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
                CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
                Assert.AreEqual(i + 1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

                CurrentDynamoModel.AddToSelection(CurrentDynamoModel.CurrentWorkspace.Nodes.Last());
                Assert.AreEqual(i + 1, DynamoSelection.Instance.Selection.Count);
            }

            CurrentDynamoModel.Copy();
            Assert.AreEqual(numNodes, CurrentDynamoModel.ClipBoard.Count);

            CurrentDynamoModel.Paste();
            Assert.AreEqual(numNodes * 2, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
        }

        [Test]
        [Category("UnitTests"), Category("Slow")]
        public void CanAdd100NodesToClipboardAndPaste()
        {
            int numNodes = 100;

            // create 100 nodes, and select them as you go
            for (int i = 0; i < numNodes; i++)
            {
                var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
                CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
                Assert.AreEqual(i + 1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

                CurrentDynamoModel.AddToSelection(addNode);
                Assert.AreEqual(i + 1, DynamoSelection.Instance.Selection.Count);
            }

            CurrentDynamoModel.Copy();
            Assert.AreEqual(numNodes, CurrentDynamoModel.ClipBoard.Count);

            CurrentDynamoModel.Paste();
            Assert.AreEqual(numNodes * 2, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
        }

        [Test]
        [Category("UnitTests")]
        public void CanCopyAndPasteAndUndoShowLabels()
        {
            var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
         
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            addNode.DisplayLabels = true;
            CurrentDynamoModel.AddToSelection(addNode);
            Assert.AreEqual(1, DynamoSelection.Instance.Selection.Count);

            CurrentDynamoModel.Copy();
            Assert.AreEqual(1, CurrentDynamoModel.ClipBoard.Count);

            CurrentDynamoModel.Paste();
            Assert.AreEqual(2, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            Assert.IsTrue(CurrentDynamoModel.CurrentWorkspace.Nodes.All(x => x.DisplayLabels));

            CurrentDynamoModel.CurrentWorkspace.Undo();
            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
            addNode.DisplayLabels = false;

            CurrentDynamoModel.ExecuteCommand(
                 new DynCmd.UpdateModelValueCommand(
                     Guid.Empty, addNode.GUID, nameof(NodeModel.DisplayLabels), "true"));
           Assert.IsTrue(addNode.DisplayLabels);

            CurrentDynamoModel.CurrentWorkspace.Undo();

            Assert.IsFalse(addNode.DisplayLabels);
        }

        [Test]
        [Category("UnitTests")]
        public void UpdateModelValue_MissingNode_ThrowsException()
        {
            var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));

            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            CurrentDynamoModel.CurrentWorkspace.RemoveAndDisposeNode(addNode);

            var command = new DynCmd.UpdateModelValueCommand(Guid.Empty, addNode.GUID, "Code", "");
            Assert.Throws<InvalidOperationException>(() => CurrentDynamoModel.CurrentWorkspace.UpdateModelValue(command.ModelGuids,
                    command.Name, command.Value));
        }

        [Test]
        [Category("UnitTests")]
        public void UpdateModelValue_EmptyList_ThrowsException()
        {
            var command = new DynCmd.UpdateModelValueCommand(Guid.Empty, new Guid[] { }, "", "");
            Assert.Throws<ArgumentNullException>(() => CurrentDynamoModel.CurrentWorkspace.UpdateModelValue(command.ModelGuids,
                    command.Name, command.Value));
        }

        [Test]
        [Category("UnitTests")]
        public void CanCopyAndPasteAndUndoInputState()
        {
            var numberNode = new DoubleInput();

            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(numberNode, false);
            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            numberNode.IsSetAsInput = true;
            CurrentDynamoModel.AddToSelection(numberNode);
            Assert.AreEqual(1, DynamoSelection.Instance.Selection.Count);

            CurrentDynamoModel.Copy();
            Assert.AreEqual(1, CurrentDynamoModel.ClipBoard.Count);

            CurrentDynamoModel.Paste();
            Assert.AreEqual(2, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            Assert.IsTrue(CurrentDynamoModel.CurrentWorkspace.Nodes.All(x => x.IsSetAsInput));

            CurrentDynamoModel.CurrentWorkspace.Undo();
            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
            numberNode.IsSetAsInput = false;

            CurrentDynamoModel.ExecuteCommand(
                 new DynCmd.UpdateModelValueCommand(
                     Guid.Empty, numberNode.GUID, nameof(NodeModel.IsSetAsInput), "true"));
            Assert.IsTrue(numberNode.IsSetAsInput);

            CurrentDynamoModel.CurrentWorkspace.Undo();

            Assert.IsFalse(numberNode.IsSetAsInput);
        }

        [Test]
        [Category("UnitTests")]
        public void CanCopyAndPasteAndUndoOutputState()
        {
            var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));

            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            addNode.IsSetAsOutput = true;
            CurrentDynamoModel.AddToSelection(addNode);
            Assert.AreEqual(1, DynamoSelection.Instance.Selection.Count);

            CurrentDynamoModel.Copy();
            Assert.AreEqual(1, CurrentDynamoModel.ClipBoard.Count);

            CurrentDynamoModel.Paste();
            Assert.AreEqual(2, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            Assert.IsTrue(CurrentDynamoModel.CurrentWorkspace.Nodes.All(x => x.IsSetAsOutput));

            CurrentDynamoModel.CurrentWorkspace.Undo();
            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
            addNode.IsSetAsOutput = false;

            CurrentDynamoModel.ExecuteCommand(
                 new DynCmd.UpdateModelValueCommand(
                     Guid.Empty, addNode.GUID, nameof(NodeModel.IsSetAsOutput), "true"));
            Assert.IsTrue(addNode.IsSetAsOutput);

            CurrentDynamoModel.CurrentWorkspace.Undo();

            Assert.IsFalse(addNode.IsSetAsOutput);
        }

        [Test]
        [Category("UnitTests")]
        public void CanCopyAndPasteNodeWithRightOffset()
        {
            var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
            addNode.Height = 2;
            addNode.Width = 2;
            addNode.CenterX = 3;
            addNode.CenterY = 2;

            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            CurrentDynamoModel.AddToSelection(addNode);
            Assert.AreEqual(1, DynamoSelection.Instance.Selection.Count);

            CurrentDynamoModel.Copy();
            Assert.AreEqual(1, CurrentDynamoModel.ClipBoard.Count);

            CurrentDynamoModel.Paste();
            Assert.AreEqual(2, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            Assert.AreEqual(22, CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(1).X);
            Assert.AreEqual(21, CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(1).Y);
        }

        [Test]
        [Category("UnitTests")]
        public void CanCopyAndPaste2NodesWithRightOffset()
        {
            var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
            addNode.Height = 2;
            addNode.Width = 2;
            addNode.CenterX = 3;
            addNode.CenterY = 2;

            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            CurrentDynamoModel.AddToSelection(addNode);

            addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
            addNode.Height = 2;
            addNode.Width = 2;
            addNode.CenterX = 6;
            addNode.CenterY = 8;

            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            CurrentDynamoModel.AddToSelection(addNode);

            CurrentDynamoModel.Copy();
            Assert.AreEqual(2, CurrentDynamoModel.ClipBoard.Count);

            CurrentDynamoModel.Paste();
            Assert.AreEqual(4, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            Assert.AreEqual(22, CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(2).X);
            Assert.AreEqual(21, CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(2).Y);

            Assert.AreEqual(25, CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(3).X);
            Assert.AreEqual(27, CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(3).Y);
        }

        [Test]
        [Category("UnitTests")]
        public void CanCopyAndPasteConnectorPinsWithConnectors()
        {
            var numberNode = new DoubleInput();
            numberNode.Height = 2;
            numberNode.Width = 2;
            numberNode.CenterX = 100;
            numberNode.CenterY = 100;

            var watchNode = new Watch();
            watchNode.Height = 2;
            watchNode.Width = 2;
            watchNode.CenterX = 350;
            watchNode.CenterY = 100;

            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(numberNode, false);
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(watchNode, false);

            var connector = ConnectorModel.Make(numberNode, watchNode, 0, 0);
            Assert.IsNotNull(connector);

            var originalPin = new ConnectorPinModel(225, 100, Guid.NewGuid(), connector.GUID);
            connector.ConnectorPinModels.Add(originalPin);

            CurrentDynamoModel.AddToSelection(numberNode);
            CurrentDynamoModel.AddToSelection(watchNode);
            CurrentDynamoModel.AddToSelection(connector);
            CurrentDynamoModel.AddToSelection(originalPin);

            CurrentDynamoModel.Copy();

            Assert.AreEqual(1, CurrentDynamoModel.ClipBoard.OfType<ConnectorModel>().Count());
            Assert.AreEqual(1, CurrentDynamoModel.ClipBoard.OfType<ConnectorPinModel>().Count());

            var originalConnectorCount = CurrentDynamoModel.CurrentWorkspace.Connectors.Count();

            CurrentDynamoModel.Paste();

            Assert.AreEqual(4, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
            Assert.AreEqual(originalConnectorCount + 1, CurrentDynamoModel.CurrentWorkspace.Connectors.Count());
            Assert.AreEqual(1, DynamoSelection.Instance.Selection.OfType<ConnectorPinModel>().Count());

            var copiedConnector = CurrentDynamoModel.CurrentWorkspace.Connectors
                .First(c => c.GUID != connector.GUID);
            Assert.AreEqual(1, copiedConnector.ConnectorPinModels.Count);

            var copiedPin = copiedConnector.ConnectorPinModels.Single();
            Assert.AreEqual(copiedConnector.GUID, copiedPin.ConnectorId);
            Assert.That(copiedPin.GUID, Is.Not.EqualTo(originalPin.GUID));
        }

        [Test]
        [Category("UnitTests"), Category("Slow")]
        public void CanAdd100NodesToClipboardAndPaste3Times()
        {
            int numNodes = 100;

            // create 100 nodes, and select them as you go
            for (int i = 0; i < numNodes; i++)
            {
                var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
                CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
                Assert.AreEqual(i + 1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

                CurrentDynamoModel.AddToSelection(CurrentDynamoModel.CurrentWorkspace.Nodes.Last());

                Assert.AreEqual(i + 1, DynamoSelection.Instance.Selection.Count);
            }

            CurrentDynamoModel.Copy();

            Assert.AreEqual(numNodes, CurrentDynamoModel.ClipBoard.Count);

            int numPastes = 3;
            for (int i = 1; i <= numPastes; i++)
            {
                CurrentDynamoModel.Paste();
                Assert.AreEqual(numNodes, CurrentDynamoModel.ClipBoard.Count);
                Assert.AreEqual(numNodes * (i + 1), CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
            }
        }

        [Test]
        [Category("UnitTests")]
        public void CanAddOneNodeToClipboard()
        {
            int numNodes = 1;

            // create 100 nodes, and select them as you go
            for (int i = 0; i < numNodes; i++)
            {
                var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
                CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);

                Assert.AreEqual(i + 1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

                CurrentDynamoModel.AddToSelection(CurrentDynamoModel.CurrentWorkspace.Nodes.Last());
                Assert.AreEqual(i + 1, DynamoSelection.Instance.Selection.Count);
            }

            CurrentDynamoModel.Copy();
            Assert.AreEqual(numNodes, CurrentDynamoModel.ClipBoard.Count);
        }

        [Test]
        [Category("UnitTests")]
        public void CanCopyAndPasteDSVarArgFunctionNode()
        {
            Assert.AreEqual(0, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            const string dsVarArgFunctionName = "DSCore.String.Split@string,string[]";
            var node = new DSVarArgFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor(dsVarArgFunctionName));
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(node, false);

            // Here we check to see if we do get a DSVarArgFunction node (which
            // is what this test case is written for, other nodes will render the
            // test case meaningless).
            //
            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            CurrentDynamoModel.AddToSelection(node); // Select the only DSVarArgFunction node.
            CurrentDynamoModel.Copy(); // Copy the only DSVarArgFunction node.

            Assert.DoesNotThrow(() =>
            {
                CurrentDynamoModel.Paste(); // Nope, paste should not crash Dynamo.
            });
        }

        [Test]
        [Category("UnitTests")]
        public void DSVarArgFunctionPortsReportInputAndOutputTypes()
        {
            var concatNode = new DSVarArgFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("DSCore.String.Concat@string[]"));

            Assert.AreEqual("string[]", concatNode.InPorts[0].GetInputPortType());
            Assert.AreEqual("string", concatNode.OutPorts[0].GetOutPortType());

            var joinNode = new DSVarArgFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("DSCore.String.Join@string,string[]"));
            joinNode.VarInputController.AddInputToModel();

            Assert.AreEqual("string", joinNode.InPorts[0].GetInputPortType());
            Assert.AreEqual("string[]", joinNode.InPorts[1].GetInputPortType());
            Assert.AreEqual("string[]", joinNode.InPorts[2].GetInputPortType());
            Assert.AreEqual("string", joinNode.OutPorts[0].GetOutPortType());
        }

        [Test]
        [Category("UnitTests")]
        public void CurveMapperOutputsReportPortTypes()
        {
            var curveMapperNode = new CurveMapperNodeModel();

            Assert.AreEqual("double[]", curveMapperNode.OutPorts[0].GetOutPortType());
            Assert.AreEqual("double[]", curveMapperNode.OutPorts[1].GetOutPortType());
        }

        [Test]
        [Category("UnitTests")]
        public void StringInputOutputReportsPortType()
        {
            var stringNode = new StringInput();

            Assert.AreEqual("string", stringNode.OutPorts[0].GetOutPortType());
        }

        /// <summary>
        ///     Pasting an Input or Output node into the Home Workspace converts them
        ///     to a Code Block node.
        /// </summary>
        [Test]
        public void PasteInputAndOutputNodeInHomeWorkspace()
        {
            const string name = "Custom Node Creation Test";
            const string description = "Description";
            const string category = "Custom Node Category";

            CurrentDynamoModel.ExecuteCommand(new DynamoModel.CreateCustomNodeCommand(
                    Guid.NewGuid(),
                    name,
                    category,
                    description,
                    true));

            CurrentDynamoModel.ExecuteCommand(new DynamoModel.CreateNodeCommand(
                new Symbol(),
                0, 0,
                true, true));

            CurrentDynamoModel.ExecuteCommand(new DynamoModel.CreateNodeCommand(
                new Output(),
                0, 0,
                true, true));

            foreach (var node in CurrentDynamoModel.CurrentWorkspace.Nodes)
                CurrentDynamoModel.AddToSelection(node);

            CurrentDynamoModel.Copy();

            var home = CurrentDynamoModel.Workspaces.OfType<HomeWorkspaceModel>().FirstOrDefault();
            Assert.NotNull(home);
            SelectTabByGuid(home.Guid);

            CurrentDynamoModel.Paste();

            var homeNodes = home.Nodes;

            Assert.AreEqual(2, homeNodes.Count());
            Assert.IsInstanceOf<CodeBlockNodeModel>(homeNodes.ElementAt(0));
            Assert.IsInstanceOf<CodeBlockNodeModel>(homeNodes.ElementAt(1));
        }

        [Test]
        public void UndoMoveDoesNotForceExecution()
        {
            string openPath = Path.Combine(TestDirectory, @"core\LacingTest.dyn");
            OpenModel(openPath);
            RunCurrentModel();

            var sumNodeGuid = new Guid("088365b5-4543-4e73-9430-463475147e19");
            var sumNode = CurrentDynamoModel.CurrentWorkspace.Nodes.First(node => node.GUID == sumNodeGuid);
            Assert.IsFalse(sumNode.IsModified);

            var oldX = sumNode.X;
            var newX = sumNode.X + 100;
            var newPosition = $"{newX};{sumNode.Y}";
            CurrentDynamoModel.ExecuteCommand(new DynCmd.UpdateModelValueCommand(Guid.Empty, sumNodeGuid, nameof(NodeModel.Position), newPosition));
            Assert.AreEqual(newX, sumNode.X);

            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Undo));
            Assert.AreEqual(oldX, sumNode.X);

            Assert.IsFalse(sumNode.IsModified);
        }

        /// <summary>
        /// This test is added to test if the HasUnsavedChanges can be set 
        /// correctly after node removal using an edge case
        /// </summary>
        [Test]
        public void TestHasUnsavedChangesOnNodeRemovalEdgeCase()
        {
            string openPath = Path.Combine(TestDirectory, @"core\logic\comparison\testToleranceEquals_defaultTolerance.dyn");
            OpenModel(openPath);
            // Default state after graph open
            Assert.AreEqual(false, CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);
            CurrentDynamoModel.CurrentWorkspace.RecordAndDeleteModels(
                CurrentDynamoModel.CurrentWorkspace.Nodes.Where(x=>x.GUID.Equals(new Guid("c2f69bf434be47fa8f0a4a0ceca5910b"))).ToList<ModelBase>());
            // Assert HasUnsavedChanges is true after a downstream node removal
            Assert.AreEqual(true, CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);
        }

        [Test]
        public void TestFileDirtyOnLacingChange()
        {
            string openPath = Path.Combine(TestDirectory, @"core\LacingTest.dyn");
            OpenModel(openPath);

            Assert.AreEqual(false, CurrentDynamoModel.CurrentWorkspace.CanUndo);
            Assert.AreEqual(false, CurrentDynamoModel.CurrentWorkspace.CanRedo);

            //Assert HasUnsavedChanges is false
            Assert.AreEqual(false, CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);

            Assert.AreEqual(5, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            //Get the first node and assert the lacing strategy
            var node = CurrentDynamoModel.CurrentWorkspace.Nodes.First();
            Assert.IsNotNull(node);
            Assert.AreEqual(LacingStrategy.Auto, node.ArgumentLacing);

            //change the lacing strategy
            CurrentDynamoModel.CurrentWorkspace.UpdateModelValue(new List<Guid> { node.GUID }, "ArgumentLacing", "Longest");
            Assert.AreEqual(LacingStrategy.Longest, node.ArgumentLacing);

            Assert.AreEqual(true, CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);
        }

        /// <summary>
        /// Regression test for DYN-10717: dragging/resizing a node, note, or group changes
        /// what would be written to the saved file (X/Y/Width/Height), but previously never
        /// marked the workspace dirty. RecordModelsForModification is the shared entry point
        /// every drag-completion/resize code path funnels through (StateMachine's node drag,
        /// AnnotationViewModel's group/note resize, etc.), so exercising it directly here
        /// covers all of them without needing WPF-level drag simulation.
        /// </summary>
        [Test]
        public void TestFileDirtyOnNodeModification()
        {
            string openPath = Path.Combine(TestDirectory, "core", "LacingTest.dyn");
            OpenModel(openPath);

            Assert.IsFalse(CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);

            var node = CurrentDynamoModel.CurrentWorkspace.Nodes.First();

            // Passed as ModelBase[] (not List<ModelBase>) to unambiguously call the public
            // RecordModelsForModification(IEnumerable<ModelBase>) overload, which opens its
            // own action group -- the internal List<ModelBase> overload is an exact-type
            // match that C# would otherwise prefer, and it assumes a group is already open.
            CurrentDynamoModel.CurrentWorkspace.RecordModelsForModification(new ModelBase[] { node });

            Assert.IsTrue(CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);
        }

        /// <summary>
        /// Regression test for DYN-10717: undoing the single change made since the file was
        /// opened/saved must clear HasUnsavedChanges again -- Undo previously never reset
        /// this one-way flag at all, so Save stayed enabled forever after the first edit even
        /// if the user undid it back to the exact saved state. Redoing that change should
        /// mark it dirty again.
        /// </summary>
        [Test]
        public void TestUndoRedoRestoresHasUnsavedChangesToSavedState()
        {
            string openPath = Path.Combine(TestDirectory, "core", "LacingTest.dyn");
            OpenModel(openPath);

            Assert.IsFalse(CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);

            var node = CurrentDynamoModel.CurrentWorkspace.Nodes.First();
            var newPosition = $"{node.X + 100};{node.Y}";
            CurrentDynamoModel.ExecuteCommand(new DynCmd.UpdateModelValueCommand(Guid.Empty, node.GUID, nameof(NodeModel.Position), newPosition));
            Assert.IsTrue(CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);

            // Undo the only change made since open -- back to the saved state, so clean again.
            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Undo));
            Assert.IsFalse(CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);

            // Redo re-applies the change -- dirty again.
            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Redo));
            Assert.IsTrue(CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);
        }

        /// <summary>
        /// Regression test for DYN-10717: undoing only one of two changes must not clear
        /// HasUnsavedChanges, since the workspace is still not back at the exact undo-stack
        /// depth it was at when last saved/opened.
        /// </summary>
        [Test]
        public void TestUndoingOneOfTwoChangesStaysDirty()
        {
            string openPath = Path.Combine(TestDirectory, "core", "LacingTest.dyn");
            OpenModel(openPath);

            var nodes = CurrentDynamoModel.CurrentWorkspace.Nodes.Take(2).ToList();
            CurrentDynamoModel.ExecuteCommand(new DynCmd.UpdateModelValueCommand(Guid.Empty, nodes[0].GUID, nameof(NodeModel.Position), $"{nodes[0].X + 10};{nodes[0].Y}"));
            CurrentDynamoModel.ExecuteCommand(new DynCmd.UpdateModelValueCommand(Guid.Empty, nodes[1].GUID, nameof(NodeModel.Position), $"{nodes[1].X + 10};{nodes[1].Y}"));
            Assert.IsTrue(CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);

            // Undo only the second change -- still dirty, since we're not back at the saved depth.
            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Undo));
            Assert.IsTrue(CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);
        }

        /// <summary>
        /// Regression test for a PR review comment on DYN-10717: HasUnsavedChanges can be set
        /// directly by workspace-level/administrative code paths that never go through the
        /// tagged undo-recording system (e.g. a unit-conversion node's selected units,
        /// geometry scale factor, active linter, or custom graph metadata). Undoing an
        /// unrelated, separately-tracked edit back to the exact saved undo-stack depth must
        /// not silently wipe out that independent dirty signal.
        /// </summary>
        [Test]
        public void TestIndependentDirtyFlagSurvivesUnrelatedUndo()
        {
            string openPath = Path.Combine(TestDirectory, "core", "LacingTest.dyn");
            OpenModel(openPath);

            // Simulate a workspace-level/administrative change that doesn't go through the
            // tagged undo-recording system (e.g. LinterViewModel.ActiveLinter, GeometryScalingPopup).
            CurrentDynamoModel.CurrentWorkspace.MarkAsIndependentlyModified();

            var node = CurrentDynamoModel.CurrentWorkspace.Nodes.First();
            CurrentDynamoModel.CurrentWorkspace.RecordModelsForModification(new ModelBase[] { node });
            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Undo));

            // Even though the tagged/tracked edit was fully undone (back to the saved
            // undo-depth), the independent administrative dirty flag must keep the
            // workspace marked unsaved.
            Assert.IsTrue(CurrentDynamoModel.CurrentWorkspace.HasUnsavedChanges);
        }

        /// <summary>
        /// DYN-10756: the point of WorkspaceModel.BeginUndoActionGroup is that a client applying
        /// a batch of edits in one go can have the user reverse the whole batch with a single
        /// undo, rather than one undo per operation the batch happened to be made of.
        /// </summary>
        [Test]
        public void WhenUndoActionGroupSpansTwoEditsThenOneUndoRevertsBothOfThem()
        {
            string openPath = Path.Combine(TestDirectory, "core", "LacingTest.dyn");
            OpenModel(openPath);

            var workspace = CurrentDynamoModel.CurrentWorkspace;
            var guids = workspace.Nodes.Take(2).Select(node => node.GUID).ToList();
            var originalPositions = guids.Select(guid => NodePosition(guid)).ToList();

            using (workspace.BeginUndoActionGroup())
            using (workspace.BeginAIEdit())
            {
                foreach (var guid in guids)
                {
                    MoveNodeBy(guid, 100);
                }
            }

            Assert.AreNotEqual(originalPositions[0], NodePosition(guids[0]));
            Assert.AreNotEqual(originalPositions[1], NodePosition(guids[1]));

            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Undo));

            Assert.AreEqual(originalPositions[0], NodePosition(guids[0]));
            Assert.AreEqual(originalPositions[1], NodePosition(guids[1]));

            // Both edits were reverted by that single undo, leaving nothing further to undo --
            // the batch occupies one undo step, not one per edit.
            Assert.IsFalse(workspace.CanUndo);
        }

        /// <summary>
        /// DYN-10756, DYN-11286: undo and redo are unavailable while an AI edit is recording into an
        /// open undo action group, and reported through CanUndo/CanRedo so UI bound to them disables
        /// itself. Once the AI edit ends, undo is available again even though the group is still open.
        /// </summary>
        [Test]
        public void WhenAIEditIsInProgressInUndoActionGroupThenWorkspaceRefusesUndo()
        {
            string openPath = Path.Combine(TestDirectory, "core", "LacingTest.dyn");
            OpenModel(openPath);

            var workspace = CurrentDynamoModel.CurrentWorkspace;
            var guid = workspace.Nodes.First().GUID;
            MoveNodeBy(guid, 100);
            var movedPosition = NodePosition(guid);

            Assert.IsFalse(workspace.IsUndoActionGroupOpen);
            Assert.IsTrue(workspace.CanUndo);

            using (workspace.BeginUndoActionGroup())
            {
                Assert.IsTrue(workspace.IsUndoActionGroupOpen);

                using (workspace.BeginAIEdit())
                {
                    Assert.IsFalse(workspace.CanUndo);
                    Assert.IsFalse(workspace.CanRedo);

                    CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Undo));
                    Assert.AreEqual(movedPosition, NodePosition(guid)); // Undo was refused.
                }

                Assert.IsTrue(workspace.IsUndoActionGroupOpen);
                Assert.IsTrue(workspace.CanUndo, "Undo is only blocked while an AI edit is in progress.");

                CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Undo));
                Assert.AreNotEqual(movedPosition, NodePosition(guid));
            }

            Assert.IsFalse(workspace.IsUndoActionGroupOpen);
        }

        /// <summary>
        /// DYN-10756: creating a node and then editing it is the typical shape of a batch an
        /// automation client applies inside an undo action group. The merged group then holds a
        /// creation and a modification of the same node, and redoing it must bring the node back
        /// with the edit applied rather than silently leave it out.
        /// </summary>
        [Test]
        public void WhenNodeCreatedThenEditedInUndoActionGroupThenRedoRecreatesTheEditedNode()
        {
            var workspace = CurrentDynamoModel.CurrentWorkspace;
            var cbn = new CodeBlockNodeModel(CurrentDynamoModel.LibraryServices);

            using (workspace.BeginUndoActionGroup())
            using (workspace.BeginAIEdit())
            {
                CurrentDynamoModel.ExecuteCommand(new DynCmd.CreateNodeCommand(cbn, 0, 0, true, false));
                CurrentDynamoModel.ExecuteCommand(new DynCmd.UpdateModelValueCommand(
                    Guid.Empty, cbn.GUID, "Code", "42;"));
            }

            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Undo));
            Assert.IsFalse(workspace.Nodes.Any(n => n.GUID == cbn.GUID));

            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Redo));

            var recreated = workspace.Nodes.OfType<CodeBlockNodeModel>().FirstOrDefault(n => n.GUID == cbn.GUID);
            Assert.IsNotNull(recreated);
            Assert.AreEqual("42;", recreated.Code);
        }

        /// <summary>
        /// DYN-10756: a batch that creates two nodes, connects them and then moves the first one
        /// leaves that node's creation and its move in one merged group. Redo has to recreate the
        /// node before the connector that depends on it, or the connector finds no node to attach
        /// to and is silently dropped.
        /// </summary>
        [Test]
        public void WhenConnectedNodeIsMovedInUndoActionGroupThenRedoRecreatesTheConnector()
        {
            var workspace = CurrentDynamoModel.CurrentWorkspace;
            var source = new CodeBlockNodeModel("42;", 0, 0, CurrentDynamoModel.LibraryServices, workspace.ElementResolver);
            var target = new CodeBlockNodeModel("x;", 200, 0, CurrentDynamoModel.LibraryServices, workspace.ElementResolver);

            using (workspace.BeginUndoActionGroup())
            using (workspace.BeginAIEdit())
            {
                CurrentDynamoModel.ExecuteCommand(new DynCmd.CreateNodeCommand(source, 0, 0, false, false));
                CurrentDynamoModel.ExecuteCommand(new DynCmd.CreateNodeCommand(target, 200, 0, false, false));
                CurrentDynamoModel.ExecuteCommand(new DynCmd.MakeConnectionCommand(
                    source.GUID, 0, PortType.Output, DynCmd.MakeConnectionCommand.Mode.Begin));
                CurrentDynamoModel.ExecuteCommand(new DynCmd.MakeConnectionCommand(
                    target.GUID, 0, PortType.Input, DynCmd.MakeConnectionCommand.Mode.End));
                MoveNodeBy(source.GUID, 100);
            }

            Assert.AreEqual(1, workspace.Connectors.Count());

            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Undo));
            Assert.AreEqual(0, workspace.Nodes.Count());
            Assert.AreEqual(0, workspace.Connectors.Count());

            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(DynCmd.UndoRedoCommand.Operation.Redo));

            Assert.AreEqual(2, workspace.Nodes.Count());
            var connector = workspace.Connectors.SingleOrDefault();
            Assert.IsNotNull(connector);
            Assert.AreEqual(source.GUID, connector.Start.Owner.GUID);
            Assert.AreEqual(target.GUID, connector.End.Owner.GUID);
        }

        private void MoveNodeBy(Guid nodeGuid, double offsetX)
        {
            var node = CurrentDynamoModel.CurrentWorkspace.Nodes.First(n => n.GUID == nodeGuid);
            CurrentDynamoModel.ExecuteCommand(new DynCmd.UpdateModelValueCommand(
                Guid.Empty, nodeGuid, nameof(NodeModel.Position), $"{node.X + offsetX};{node.Y}"));
        }

        private string NodePosition(Guid nodeGuid)
        {
            var node = CurrentDynamoModel.CurrentWorkspace.Nodes.First(n => n.GUID == nodeGuid);
            return $"{node.X};{node.Y}";
        }

        // SaveImage

        //[Test]
        //public void CanGoHomeWhenInDifferentWorkspace()
        //{
        //    // move to different workspace
        //    // go home
        //    // need to create new function via command
        //    //TODO: loadWorkspaceFromFileCommand
        //}

        // SaveAsCommand

        [Test]
        public void CanSaveAsEmptyFile()
        {
            string fn = "ruthlessTurtles.dyn";
            string path = Path.Combine(TempFolder, fn);

            CurrentDynamoModel.CurrentWorkspace.Save(path);

            var tempFldrInfo = new DirectoryInfo(TempFolder);
            Assert.AreEqual(1, tempFldrInfo.GetFiles().Length);
            Assert.AreEqual(fn, tempFldrInfo.GetFiles()[0].Name);
        }

        [Test]
        public void CanSaveAsFileWithNodesInIt()
        {
            int numNodes = 100;

            for (int i = 0; i < numNodes; i++)
            {
                var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
                CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
                Assert.AreEqual(i + 1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
            }

            string fn = "ruthlessTurtles.dyn";
            string path = Path.Combine(TempFolder, fn);
            CurrentDynamoModel.CurrentWorkspace.Save(path);

            var tempFldrInfo = new DirectoryInfo(TempFolder);
            Assert.AreEqual(1, tempFldrInfo.GetFiles().Length);
            Assert.AreEqual(fn, tempFldrInfo.GetFiles()[0].Name);
        }

        // SaveCommand

        [Test]
        [Category("UnitTests")]
        public void CannotSaveEmptyWorkspaceIfSaveIsCalledWithoutSettingPath()
        {
            Assert.Throws<ArgumentNullException>(() => CurrentDynamoModel.CurrentWorkspace.Save(CurrentDynamoModel.CurrentWorkspace.FileName));
            Assert.AreEqual(CurrentDynamoModel.CurrentWorkspace.FileName, string.Empty);
        }

        [Test]
        [Category("UnitTests")]
        public void CannotSavePopulatedWorkspaceIfSaveIsCalledWithoutSettingPath()
        {
            int numNodes = 100;

            for (int i = 0; i < numNodes; i++)
            {
                var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
                CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
                Assert.AreEqual(i + 1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());
            }

            Assert.Throws<ArgumentNullException>(() => CurrentDynamoModel.CurrentWorkspace.Save(CurrentDynamoModel.CurrentWorkspace.FileName));
            Assert.AreEqual(CurrentDynamoModel.CurrentWorkspace.FileName, string.Empty);
        }

        [Test]
        [Category("UnitTests")]
        public void CanSelectAndNotThrowExceptionWhenPassedIncorrectType()
        {
            int numNodes = 100;

            // select all of them one by one
            for (int i = 0; i < numNodes; i++)
            {
                CurrentDynamoModel.OnRequestSelect(this, new ModelEventArgs(null));
            }
        }

        [Test]
        [Category("UnitTests")]
        public void CanStayHomeWhenInHomeWorkspace()
        {
            var home = CurrentDynamoModel.Workspaces.OfType<HomeWorkspaceModel>().FirstOrDefault();
            for (int i = 0; i < 20; i++)
            {
                CurrentDynamoModel.CurrentWorkspace = home;
                Assert.AreEqual(true, CurrentDynamoModel.CurrentWorkspace == home);
            }
        }

        [Test]
        [Category("UnitTests")]
        public void TestRecordModelsForModificationWithEmptyInput()
        {
            WorkspaceModel workspace = CurrentDynamoModel.CurrentWorkspace;
            Assert.AreEqual(false, workspace.CanUndo);

            // Calling the method with a null argument.
            WorkspaceModel.RecordModelsForModification(null, workspace.UndoRecorder);
            Assert.AreEqual(false, workspace.CanUndo);

            // Calling the method with an empty list.
            List<ModelBase> models = new List<ModelBase>();
            WorkspaceModel.RecordModelsForModification(models, workspace.UndoRecorder);
            Assert.AreEqual(false, workspace.CanUndo);

            // Calling the method with a list full of null.
            models.Add(null);
            models.Add(null);
            WorkspaceModel.RecordModelsForModification(models, workspace.UndoRecorder);
            Assert.AreEqual(false, workspace.CanUndo);
        }

        [Test]
        [Category("UnitTests")]
        public void TestRecordCreatedModelsWithEmptyInput()
        {
            WorkspaceModel workspace = CurrentDynamoModel.CurrentWorkspace;
            Assert.AreEqual(false, workspace.CanUndo);

            // Calling the method with a null argument.
            workspace.RecordCreatedModels(null);
            Assert.AreEqual(false, workspace.CanUndo);

            // Calling the method with an empty list.
            List<ModelBase> models = new List<ModelBase>();
            workspace.RecordCreatedModels(models);
            Assert.AreEqual(false, workspace.CanUndo);

            // Calling the method with a list full of null.
            models.Add(null);
            models.Add(null);
            workspace.RecordCreatedModels(models);
            Assert.AreEqual(false, workspace.CanUndo);
        }

        [Test]
        [Category("UnitTests")]
        public void TestRecordAndDeleteModelsWithEmptyInput()
        {
            WorkspaceModel workspace = CurrentDynamoModel.CurrentWorkspace;
            Assert.AreEqual(false, workspace.CanUndo);

            // Calling the method with a null argument.
            workspace.RecordAndDeleteModels(null);
            Assert.AreEqual(false, workspace.CanUndo);

            // Calling the method with an empty list.
            List<ModelBase> models = new List<ModelBase>();
            workspace.RecordAndDeleteModels(models);
            Assert.AreEqual(false, workspace.CanUndo);

            // Calling the method with a list full of null.
            models.Add(null);
            models.Add(null);
            workspace.RecordAndDeleteModels(models);
            Assert.AreEqual(false, workspace.CanUndo);
        }

        [Test]
        [Category("UnitTests")]
        public void CanSumTwoNumbers()
        {
            var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(new CodeBlockNodeModel("2", 100.0, 100.0, CurrentDynamoModel.LibraryServices, CurrentDynamoModel.CurrentWorkspace.ElementResolver), false);
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(new CodeBlockNodeModel("2", 100.0, 100.0, CurrentDynamoModel.LibraryServices, CurrentDynamoModel.CurrentWorkspace.ElementResolver), false);
            CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(new Watch { X = 100, Y = 300 }, false);

            ConnectorModel.Make(CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(1), CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(0), 0, 0);
            ConnectorModel.Make(CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(2), CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(0), 0, 1);
            ConnectorModel.Make(CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(0), CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(3), 0, 0);

            BeginRun();

            Thread.Sleep(250);

            Assert.AreEqual(CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(3) is Watch, true);

            var w = (Watch)CurrentDynamoModel.CurrentWorkspace.Nodes.ElementAt(3);
            Assert.AreEqual(4.0, w.CachedValue);
        }

        [Test]
        public void CanOpenDSVarArgFunctionFile()
        {
            string openPath = Path.Combine(TestDirectory,
                @"core\dsfunction\dsvarargfunction.dyn");
            OpenModel(openPath);

            Assert.AreEqual(1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            var node = CurrentDynamoModel.CurrentWorkspace.NodeFromWorkspace<DSVarArgFunction>(
                Guid.Parse("a182d3f8-bb7d-4480-8aa5-eaacd6161415"));

            Assert.IsNotNull(node);
            Assert.IsNotNull(node.Controller.Definition);
            Assert.AreEqual(3, node.InPorts.Count);
        }

        [Test]
        public void CanOpenDoubleInputFile()
        {
            string openPath = Path.Combine(TestDirectory,
                @"core\number\TestNumberDeserialization.dyn");
            OpenModel(openPath);

            Assert.AreEqual(3, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

            var node1 = CurrentDynamoModel.CurrentWorkspace.NodeFromWorkspace<DoubleInput>(
                Guid.Parse("6fc905f8533f433a90fe4b9181463d53"));
            Assert.IsNotNull(node1);
            Assert.AreEqual(node1.Value, "1");

            var node2 = CurrentDynamoModel.CurrentWorkspace.NodeFromWorkspace<DoubleInput>(
                Guid.Parse("d40969e40f3449dfb7eb20317ff91752"));
            Assert.IsNotNull(node2);
            Assert.AreEqual(node2.Value, "1");

            var node3 = CurrentDynamoModel.CurrentWorkspace.NodeFromWorkspace<DoubleInput>(
                Guid.Parse("8d298e3f574a420b8c789829951da295"));
            Assert.IsNotNull(node3);
            Assert.AreEqual(node3.Value, "1.1");
        }

        [Test]
        [Category("UnitTests")]
        public void SelectionDoesNotChangeWhenAddingAlreadySelectedNode()
        {
            int numNodes = 100;

            // create 100 nodes, and select them as you go
            for (int i = 0; i < numNodes; i++)
            {
                var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
                CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode, false);
                Assert.AreEqual(i + 1, CurrentDynamoModel.CurrentWorkspace.Nodes.Count());

                CurrentDynamoModel.AddToSelection(CurrentDynamoModel.CurrentWorkspace.Nodes.Last());
                Assert.AreEqual(i + 1, DynamoSelection.Instance.Selection.Count);
            }

            // the number selected stays the same
            for (int i = 0; i < numNodes; i++)
            {
                CurrentDynamoModel.AddToSelection(CurrentDynamoModel.CurrentWorkspace.Nodes.Last());
                Assert.AreEqual(numNodes, DynamoSelection.Instance.Selection.Count);
            }
        }

        [Test]
        [Category("RegressionTests")]
        public void Defect_MAGN_3166()
        {
            // Create the node with given information.
            NodeModel node =
                new DSVarArgFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("DSCore.List.Join@var[]..[]"));
            CurrentDynamoModel.ExecuteCommand(new DynCmd.CreateNodeCommand(node, 0, 0, true, false));

            var nodeGuid = node.GUID;

            // The node sound be found, and it should be a DSVarArgFunction.
            var workspace = CurrentDynamoModel.CurrentWorkspace;
            Assert.IsNotNull(node);

            // Delete the node and ensure it is gone.
            CurrentDynamoModel.ExecuteCommand(new DynCmd.DeleteModelCommand(nodeGuid));
            node = workspace.NodeFromWorkspace(nodeGuid);
            Assert.IsNull(node);

            // Perform undo operation.
            var undoOperation = DynCmd.UndoRedoCommand.Operation.Undo;
            CurrentDynamoModel.ExecuteCommand(new DynCmd.UndoRedoCommand(undoOperation));

            // Now that deletion is undone, ensure the node exists.
            node = workspace.NodeFromWorkspace(nodeGuid);
            Assert.IsNotNull(node);
            Assert.IsNotNull(node as DSVarArgFunction);
        }

        [Test]
        [Category("UnitTests")]
        public void ValidateWrongConnectionIsNotCreated()
        {
            //MAGN-7334 Add test case for checking wrong connector is not created

            var numberGuid = Guid.NewGuid().ToString();
            var numberName = "Number";
            var pointGuid = Guid.NewGuid().ToString();
            var pointName = "List.Create";
            var unexistingNodeGuid = Guid.NewGuid().ToString();

            var commands = new List<DynamoModel.ModelBasedRecordableCommand>
            {
                new DynamoModel.CreateNodeCommand(numberGuid,
                    numberName, 0, 0, false, false),
                new DynamoModel.CreateNodeCommand(pointGuid,
                    pointName, 0, 0, false, false),
                new DynamoModel.ModelEventCommand(pointGuid, "AddInPort"),

                new DynamoModel.MakeConnectionCommand(numberGuid, 0, PortType.Output,
                    DynamoModel.MakeConnectionCommand.Mode.Begin),
                new DynamoModel.MakeConnectionCommand(unexistingNodeGuid, 0,
                    PortType.Input, DynamoModel.MakeConnectionCommand.Mode.End),

                new DynamoModel.MakeConnectionCommand(unexistingNodeGuid, 0,
                    PortType.Output, DynamoModel.MakeConnectionCommand.Mode.Begin),
                new DynamoModel.MakeConnectionCommand(pointGuid, 0, PortType.Input,
                    DynamoModel.MakeConnectionCommand.Mode.End)
            };

            commands.ForEach(c =>
            {
                try
                {
                    CurrentDynamoModel.ExecuteCommand(c);
                }
                catch
                {
                    // Make sure that only MakeConnectionCommand throws an exception
                    Assert.IsInstanceOf<DynamoModel.MakeConnectionCommand>(c);
                }
            });

            Assert.IsFalse(CurrentDynamoModel.CurrentWorkspace.Connectors.Any());
        }

        private void CreateNodeAndPorts(int count)
        {
            var pointGuid = Guid.NewGuid().ToString();
            const string pointName = "List.Create";

            var commands = new List<DynamoModel.ModelBasedRecordableCommand>
            {
                new DynamoModel.CreateNodeCommand(pointGuid,
                    pointName, 0, 0, false, false),
                new DynamoModel.ModelEventCommand(pointGuid, "SetInPortCount", count),
            };

            commands.ForEach(c => { CurrentDynamoModel.ExecuteCommand(c); });
        }

        [Test]
        [Category("UnitTests")]
        public void ModelEventCommand_SetInPortCount_nPortsRequested_nPortsCreated()
        {
            CreateNodeAndPorts(2);

            var node = CurrentDynamoModel.CurrentWorkspace.Nodes.FirstOrDefault();
            Assert.NotNull(node);
            Assert.AreEqual(node.InPorts.Count, 2);
        }

        [Test]
        [Category("UnitTests")]
        public void ModelEventCommand_SetInPortCount_Zero_LeavesOnePort()
        {
            CreateNodeAndPorts(0);

            var node = CurrentDynamoModel.CurrentWorkspace.Nodes.FirstOrDefault();
            Assert.NotNull(node);
            Assert.AreEqual(node.InPorts.Count, 1);
        }

        [Test]
        public void UpstreamNodesComputedCorrectly()
        {
            string openPath = Path.Combine(TestDirectory, @"core\transpose.dyn");
            //this should compute all upstream nodes on each node from the roots down
            OpenModel(openPath);

            //this asserts that each node's UpstreamCache contains the same list as the recursively computed AllUpstreamNodes
            foreach (var node in CurrentDynamoModel.CurrentWorkspace.Nodes)
            {
                Assert.IsTrue(node.UpstreamCache.SetEquals(node.AllUpstreamNodes(new List<NodeModel>())));
            }
        }

        [Test]
        [Category("UnitTests")]
        public void UpdatingAWorkspaceWithExtraViewInfo_DoesNotDupliateNotesAndGroups()
        {
            //add a node to the currentWorkspace
            var addNode = new DSFunction(CurrentDynamoModel.LibraryServices.GetFunctionDescriptor("+"));
            this.CurrentDynamoModel.CurrentWorkspace.AddAndRegisterNode(addNode);
            //put the node in a group
            DynamoSelection.Instance.Selection.Add(addNode);
            //create the group around selected node
            Guid groupid = Guid.NewGuid();
            var annotation = this.CurrentDynamoModel.CurrentWorkspace.AddAnnotation("This is a test group", groupid);

            Assert.AreEqual(this.CurrentDynamoModel.CurrentWorkspace.Annotations.Count(), 1);

            //add a note the current workspace
            var newNote = new NoteModel(100, 100, "someText", Guid.NewGuid());
            this.CurrentDynamoModel.CurrentWorkspace.AddNote(newNote, false);

            //now call update with some test data

            var mockViewBlock = new ExtraWorkspaceViewInfo();
            mockViewBlock.Annotations = new[] {
                new ExtraAnnotationViewInfo()
                { Id =groupid.ToString(),
                    Title = annotation.AnnotationText,
                    Nodes =annotation.Nodes.Select(x=>x.GUID.ToString()).ToList(),
                    FontSize = annotation.FontSize,
                    Background = annotation.Background,
                    Left = annotation.X,
                    Top = annotation.Y,
                },

                new ExtraAnnotationViewInfo()
                { Id =newNote.GUID.ToString(),
                    Title = newNote.Text,
                    Nodes = new List<string>(),
                    Left = annotation.X,
                    Top = annotation.Y,
                }
            };


            this.CurrentDynamoModel.CurrentWorkspace.UpdateWithExtraWorkspaceViewInfo(mockViewBlock);
            Assert.AreEqual(1, this.CurrentDynamoModel.CurrentWorkspace.Annotations.Count());
            Assert.AreEqual(1, this.CurrentDynamoModel.CurrentWorkspace.Notes.Count());
        }

        [Test]
        public void CannotRemoveDefaultDSVarArgFunctionPorts()
        {
            // Arrange
            string openPath = Path.Combine(TestDirectory, @"core\dsfunction\StringSplit.dyn");
            OpenModel(openPath);
            var nodeGuid = Guid.Parse("c969eca6005a4273aee4ed8ddd73f3ab");
            var node = CurrentDynamoModel.CurrentWorkspace.NodeFromWorkspace<DSVarArgFunction>(nodeGuid);
            int portCountBefore = node.InPorts.Count;

            // Act
            CurrentDynamoModel.ExecuteCommand(new DynCmd.ModelEventCommand(nodeGuid, "AddInPort", 1));
            int portCountAfterAdd = node.InPorts.Count;
            CurrentDynamoModel.ExecuteCommand(new DynCmd.ModelEventCommand(nodeGuid, "RemoveInPort", 1));
            CurrentDynamoModel.ExecuteCommand(new DynCmd.ModelEventCommand(nodeGuid, "RemoveInPort", 1));
            int portCountAfterRemove = node.InPorts.Count;

            // Assert
            Assert.AreEqual(2, portCountBefore);
            Assert.AreEqual(3, portCountAfterAdd);
            Assert.AreEqual(2, portCountAfterRemove);
        }

        [Test]
        public void TestBooleanCoercion()
        {
            string openPath = Path.Combine(TestDirectory, @"core\BooleanCoercion.dyn");
            OpenModel(openPath);
            RunCurrentModel();

            var node = GetModel().CurrentWorkspace.NodeFromWorkspace("265a1b106dac45c79df90ceb419c0e65");
            Assert.IsNotNull(node);
            var val = node.AstIdentifierBase;
            AssertValue(val, false);

            node = GetModel().CurrentWorkspace.NodeFromWorkspace("13d48579c53e4e71898b68625f50a8c9");
            Assert.IsNotNull(node);
            val = node.GetAstIdentifierForOutputIndex(0).Value;
            AssertValue(val, false);
        }
    }
}
