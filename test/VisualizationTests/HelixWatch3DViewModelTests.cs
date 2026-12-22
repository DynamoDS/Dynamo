using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using System.Xml;
using CoreNodeModels;
using CoreNodeModels.Input;
using Dynamo;
using Dynamo.Configuration;
using Dynamo.Controls;
using Dynamo.Graph;
using Dynamo.Graph.Nodes;
using Dynamo.Graph.Workspaces;
using Dynamo.Models;
using Dynamo.Scheduler;
using Dynamo.Tests;
using Dynamo.UI;
using Dynamo.Utilities;
using Dynamo.ViewModels;
using Dynamo.Views;
using Dynamo.Visualization;
using Dynamo.Wpf.Rendering;
using Dynamo.Wpf.ViewModels.Watch3D;
using DynamoCoreWpfTests.Utility;
using DynamoShapeManager;
using HelixToolkit.SharpDX.Core;
using HelixToolkit.Wpf.SharpDX;
using NUnit.Framework;
using SharpDX;
using SystemTestServices;
using TestServices;
using Watch3DNodeModels;
using Watch3DNodeModelsWpf;
using Color = System.Windows.Media.Color;
using GeometryModel3D = HelixToolkit.Wpf.SharpDX.GeometryModel3D;

namespace WpfVisualizationTests
{
    /// <summary>
    /// The standard SystemTestBase uses a DefaultWatch3DViewModel.
    /// In order to test visualizations, the VisualizationTest class,
    /// uses a HelixWatch3DViewModel supplied as part of the
    /// DynamoViewModel's start configuration.
    /// </summary>
    public class VisualizationTest : SystemTestBase
    {
        protected IEnumerable<Element3D> BackgroundPreviewGeometry
        {
            get { return ((HelixWatch3DViewModel)ViewModel.BackgroundPreviewViewModel).SceneItems; }
        }

        protected override void GetLibrariesToPreload(List<string> libraries)
        {
            libraries.Add("ProtoGeometry.dll");
            libraries.Add("DSCPython.dll");
            libraries.Add("DesignScriptBuiltin.dll");
            libraries.Add("DSCoreNodes.dll");
            libraries.Add("GeometryColor.dll");
            libraries.Add("VMDataBridge.dll");
            //don't import FFITarget for all tests, it currently causes a conflict with many geometry nodes.
            //libraries.Add("FFITarget.dll");
            base.GetLibrariesToPreload(libraries);
        }

        protected override void StartDynamo(TestSessionConfiguration testConfig)
        {
            // Add Dynamo Core location to the PATH system environment variable.
            // This is to make sure dependencies(e.g.Helix assemblies) can be located.
            var path = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Process) + ";" + testConfig.DynamoCorePath;
            Environment.SetEnvironmentVariable("Path", path, EnvironmentVariableTarget.Process);

            var preloader = new Preloader(testConfig.DynamoCorePath, new[] { testConfig.RequestedLibraryVersion2 });
            preloader.Preload();

            var preloadedLibraries = new List<string>();
            GetLibrariesToPreload(preloadedLibraries);

            if (preloadedLibraries.Any())
            {
                if (pathResolver == null)
                    pathResolver = new TestPathResolver();

                var pr = pathResolver as TestPathResolver;
                foreach (var preloadedLibrary in preloadedLibraries.Distinct())
                {
                    pr.AddPreloadLibraryPath(preloadedLibrary);
                }
            }

            Model = CreateModel(new DynamoModel.DefaultStartConfiguration()
            {
                StartInTestMode = true,
                PathResolver = pathResolver,
                GeometryFactoryPath = preloader.GeometryFactoryPath,
                ProcessMode = TaskProcessMode.Synchronous,
                Preferences = PreferenceSettings.Instance
            });

            Model.EvaluationCompleted += Model_EvaluationCompleted;

            var vmConfig = CreateViewModelStartConfiguration();
            vmConfig.DynamoModel = Model;

            ViewModel = DynamoViewModel.Start(vmConfig);

            // Disable edge rendering to ensure that curve counts are correct.
            // because preferences settings is now a sinleton prefs changes can affect other tests.
            ViewModel.RenderPackageFactoryViewModel.ShowEdges = false;

            //create the view
            View = new DynamoView(ViewModel);
            View.Show();

            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        }

        /// <summary>
        /// Derived test classes can override this method to provide a customized Dynamo model.
        /// </summary>
        protected virtual DynamoModel CreateModel(DynamoModel.IStartConfiguration configuration)
        {
            return DynamoModel.Start(configuration);
        }

        /// <summary>
        /// Derived test classes can override this method to provide a customized view model configuration.
        /// </summary>
        protected virtual DynamoViewModel.StartConfiguration CreateViewModelStartConfiguration()
        {
            return new DynamoViewModel.StartConfiguration()
            {
                DynamoModel = Model,
                Watch3DViewModel = HelixWatch3DViewModel.TryCreateHelixWatch3DViewModel(
                    null,
                    new Watch3DViewModelStartupParams(Model),
                    Model.Logger)
            };
        }

        private void Model_EvaluationCompleted(object sender, EvaluationCompletedEventArgs e)
        {
            DispatcherUtil.DoEvents();
        }

        protected void OpenVisualizationTest(string fileName)
        {
            string relativePath = Path.Combine(
                GetTestDirectory(ExecutingDirectory),
                string.Format(@"core\visualization\{0}", fileName));

            if (!File.Exists(relativePath))
            {
                throw new FileNotFoundException("The specified .dyn file could not be found.");
            }

            ViewModel.OpenCommand.Execute(relativePath);
        }

        public override void TearDown()
        {
            Model.EvaluationCompleted -= Model_EvaluationCompleted;
            base.TearDown();
            //ensure dispatcher queue is flushed after view is closed to make sure
            //unloaded event is fired.
            DispatcherUtil.DoEvents();
        }
    }

    [TestFixture]
    public class HelixWatch3DViewModelTests : VisualizationTest
    {
        protected Watch3DView BackgroundPreview
        {
            get
            {
                return (Watch3DView) View.background_grid.Children().
                    FirstOrDefault(c => c is Watch3DView);
            }
        }

        #region node tests

        [Test]
        public void Node_RenderingUpToDate()
        {
            var model = ViewModel.Model;

            OpenVisualizationTest("ASM_points_line.dyn");

            Assert.True(BackgroundPreviewGeometry.HasNumberOfPointsCurvesAndMeshes(7, 6, 0));

            //now flip off the preview on one of the points
            //and ensure that the visualization updates without re-running
            var p1 = model.CurrentWorkspace.Nodes.First(x => x.GUID.ToString() == "a7c70c13-cc62-41a6-85ed-dc42e788181d");
            p1.UpdateValue(new UpdateValueParams("IsVisible", "false"));

            Assert.True(BackgroundPreviewGeometry.HasNumberOfPointsCurvesAndMeshes(7, 6, 0));
            Assert.AreEqual(1, BackgroundPreviewGeometry.NumberOfInvisiblePoints());

            //flip off the lines node
            var l1 = model.CurrentWorkspace.Nodes.First(x => x.GUID.ToString() == "7c1cecee-43ed-43b5-a4bb-5f71c50341b2");
            l1.UpdateValue(new UpdateValueParams("IsVisible", "false"));

            Assert.True(BackgroundPreviewGeometry.HasNumberOfPointsCurvesAndMeshes(7, 6, 0));
            Assert.AreEqual(1, BackgroundPreviewGeometry.NumberOfInvisibleCurves());

            //flip those back on and ensure the visualization returns
            p1.UpdateValue(new UpdateValueParams("IsVisible", "true"));
            l1.UpdateValue(new UpdateValueParams("IsVisible", "true"));

            Assert.True(BackgroundPreviewGeometry.HasNumberOfPointsCurvesAndMeshes(7, 6, 0));
            Assert.AreEqual(BackgroundPreviewGeometry.NumberOfInvisibleCurves(), 0);
        }

        [Test]
        public void Node_PropertiesDeserialization()
        {
            OpenVisualizationTest("HelixWatch3dNodeViewModel_PropertiesDeserialization.dyn");
            Watch3DView view = FindFirstWatch3DNodeView();
            Assert.NotNull(view);
            Assert.AreEqual(300.0, view.Width);
            HelixWatch3DNodeViewModel helixNodeViewModel = view.ViewModel as HelixWatch3DNodeViewModel;
            Assert.NotNull(helixNodeViewModel);
            Assert.AreEqual(48.66565, helixNodeViewModel.Camera.Position.X, 0.01);
        }

        /// <summary>
        /// This test uses a Dynamo graph that has a sphere creation node (with Preview disabled) connected to a Watch3D node.
        /// It ensures that the Watch3D still renders the sphere.
        /// </summary>
        [Test]
        public void Node_IgnoreIsVisible()
        {
            OpenVisualizationTest("HelixWatch3dNodeViewModel_IgnoreIsVisible.dyn");
            Watch3DView view = FindFirstWatch3DNodeView();
            HelixWatch3DNodeViewModel helixNodeViewModel = view.ViewModel as HelixWatch3DNodeViewModel;
            Assert.AreEqual(1, helixNodeViewModel.SceneItems.TotalMeshes());
            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalMeshes());
        }

        [Test]
        public void Node_PreviewToggled_RenderingUpToDate()
        {
            var model = ViewModel.Model;

            OpenVisualizationTest("ASM_points_line.dyn");

            // Verify that visualizations match our expectations
            Assert.True(BackgroundPreviewGeometry.HasNumberOfPointsCurvesAndMeshes(7, 6, 0));

            var watch3D = Model.CurrentWorkspace.FirstNodeFromWorkspace<Watch3D>();
            Assert.NotNull(watch3D);

            var view = FindFirstWatch3DNodeView();
            var vm = view.ViewModel as HelixWatch3DNodeViewModel;
            Assert.NotNull(vm);

            Assert.True(vm.SceneItems.HasNumberOfPointsCurvesAndMeshes(0,6,0));
        }

        [Test]
        public void Node_InputDisconnected_NodeRendersAreCleared()
        {
            var model = ViewModel.Model;

            OpenVisualizationTest("ASM_points_line.dyn");

            Assert.True(BackgroundPreviewGeometry.HasNumberOfPointsCurvesAndMeshes(7,6,0));

            var lineNode =
                model.CurrentWorkspace.Nodes.FirstOrDefault(
                    x => x.GUID.ToString() == "7c1cecee-43ed-43b5-a4bb-5f71c50341b2");
            var port = lineNode.InPorts.First();
            port.Connectors.First().Delete();

            Assert.AreEqual(BackgroundPreviewGeometry.TotalCurves(), 0);
        }

        [Test]
        public void Node_Removed_VisualizationsDeleted()
        {
            var model = ViewModel.Model;

            OpenVisualizationTest("ASM_points.dyn");

            Assert.AreEqual(4, model.CurrentWorkspace.Nodes.Count());
            Assert.AreEqual(4, model.CurrentWorkspace.Connectors.Count());

            Assert.AreEqual(BackgroundPreviewGeometry.TotalPoints(), 6);

            var pointNode =
                model.CurrentWorkspace.Nodes.FirstOrDefault(
                    x => x.GUID.ToString() == "0b472626-e18f-404a-bec4-d84ad7f33011");
            var modelsToDelete = new List<ModelBase> { pointNode };
            model.DeleteModelInternal(modelsToDelete);

            ViewModel.HomeSpace.HasUnsavedChanges = false;

            Assert.AreEqual(BackgroundPreviewGeometry.TotalPoints(), 0);
        }

        /// <summary>
        /// Captures the render packages a node hands to the background preview the next time they regenerate.
        /// </summary>
        private RenderPackageCache CaptureRenderPackages(NodeModel node)
        {
            RenderPackageCache captured = null;
            Action<NodeModel, RenderPackageCache> handler = (n, packages) => captured = packages;

            node.RenderPackagesUpdated += handler;
            try
            {
                ((HelixWatch3DViewModel)ViewModel.BackgroundPreviewViewModel).RegenerateAllPackages();
                DispatcherUtil.DoEvents();
            }
            finally
            {
                node.RenderPackagesUpdated -= handler;
            }

            Assert.IsNotNull(captured, "The node did not raise RenderPackagesUpdated.");
            Assert.IsFalse(captured.IsEmpty(), "The node produced no render packages.");
            return captured;
        }

        [Test]
        public void WhenQueuedPackagesBelongToLiveNodeThenGeometryIsAdded()
        {
            OpenVisualizationTest("ASM_points.dyn");
            var pointNode = Model.CurrentWorkspace.Nodes.First(
                x => x.GUID.ToString() == "0b472626-e18f-404a-bec4-d84ad7f33011");
            var packages = CaptureRenderPackages(pointNode);
            var viewModel = (HelixWatch3DViewModel)ViewModel.BackgroundPreviewViewModel;
            viewModel.RemoveGeometryForNode(pointNode);
            DispatcherUtil.DoEvents();
            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalPoints());

            viewModel.GenerateViewGeometryFromRenderPackagesAndRequestUpdate(packages);

            Assert.AreEqual(6, BackgroundPreviewGeometry.TotalPoints());
        }

        [Test]
        public void WhenNodeIsRemovedBeforeQueuedPackagesAreAddedThenNoGeometryIsRecreated()
        {
            OpenVisualizationTest("ASM_points.dyn");
            var pointNode = Model.CurrentWorkspace.Nodes.First(
                x => x.GUID.ToString() == "0b472626-e18f-404a-bec4-d84ad7f33011");
            var packages = CaptureRenderPackages(pointNode);

            Model.DeleteModelInternal(new List<ModelBase> { pointNode });
            DispatcherUtil.DoEvents();
            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalPoints());

            ((HelixWatch3DViewModel)ViewModel.BackgroundPreviewViewModel)
                .GenerateViewGeometryFromRenderPackagesAndRequestUpdate(packages);

            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalPoints());
        }

        [Test]
        public void WhenCodeBlockIsRemovedBeforeQueuedPackagesAreAddedThenNoGeometryIsRecreated()
        {
            OpenVisualizationTest("CreatePoint.dyn");
            var codeBlockNode = ViewModel.CurrentSpace.NodeFromWorkspace<CodeBlockNodeModel>(
                Guid.Parse("7883d92a-ef8b-4e05-8c7d-46cfc627c994"));
            Assert.AreEqual(1, BackgroundPreviewGeometry.TotalPoints());
            var packages = CaptureRenderPackages(codeBlockNode);

            Model.DeleteModelInternal(new List<ModelBase> { codeBlockNode });
            DispatcherUtil.DoEvents();
            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalPoints());

            ((HelixWatch3DViewModel)ViewModel.BackgroundPreviewViewModel)
                .GenerateViewGeometryFromRenderPackagesAndRequestUpdate(packages);

            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalPoints());
        }

        [Test]
        public void Node_Labels_Render()
        {
            var model = ViewModel.Model;

            OpenVisualizationTest("Labels.dyn");

            // check all the nodes and connectors are loaded
            Assert.AreEqual(3, model.CurrentWorkspace.Nodes.Count());

            //before we run the expression, confirm that all nodes
            //have label display set to false - the default
            Assert.IsTrue(ViewModel.HomeSpace.Nodes.All(x => x.DisplayLabels != true));

            var cbn =
                model.CurrentWorkspace.Nodes.FirstOrDefault(
                    x => x.GUID.ToString() == "fdec3b9b-56ae-4d01-85c2-47b8425e3130") as
                    CodeBlockNodeModel;
            Assert.IsNotNull(cbn);

            var elementResolver = model.CurrentWorkspace.ElementResolver;
            cbn.SetCodeContent("Autodesk.Point.ByCoordinates(a<1>,a<1>,a<1>);", elementResolver);

            Assert.AreEqual(4, BackgroundPreviewGeometry.TotalPoints());

            cbn.DisplayLabels = true;
            Assert.AreEqual(4, BackgroundPreviewGeometry.TotalText());

            cbn.SetCodeContent("Autodesk.Point.ByCoordinates(a<1>,a<2>,a<3>);", elementResolver);

            Assert.DoesNotThrow(() => ViewModel.HomeSpace.Run());

            Assert.AreEqual(64, BackgroundPreviewGeometry.TotalPoints());
            Assert.AreEqual(64, BackgroundPreviewGeometry.TotalText());

            cbn.DisplayLabels = false;

            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalText());
        }

        [Test]
        public void Node_LabelsOnCurves_Render()
        {
            var model = ViewModel.Model;

            OpenVisualizationTest("ASM_points_line.dyn");

            // check all the nodes and connectors are loaded
            Assert.AreEqual(7, model.CurrentWorkspace.Nodes.Count());

            //before we run the expression, confirm that all nodes
            //have label display set to false - the default
            Assert.IsTrue(ViewModel.HomeSpace.Nodes.All(x => x.DisplayLabels != true));

            // run the expression
            var ws = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;
            ws.RunSettings.RunType = RunType.Automatic;

            Assert.AreEqual(6, BackgroundPreviewGeometry.TotalCurves());

            //label displayed should be possible now because
            //some nodes have values. toggle on label display
            var crvNode =
                model.CurrentWorkspace.Nodes.FirstOrDefault(
                    x => x.GUID.ToString() == "7c1cecee-43ed-43b5-a4bb-5f71c50341b2");
            Assert.IsNotNull(crvNode);
            crvNode.DisplayLabels = true;

            Assert.AreEqual(6, BackgroundPreviewGeometry.TotalText());
        }

        [Test]
        public void Node_VisibilityOff_CachedValueUpdated_VisibilityOn_RenderDataCorrect()
        {
            var model = ViewModel.Model;

            OpenVisualizationTest("ASM_points_line.dyn");

            Assert.True(BackgroundPreviewGeometry.HasNumberOfPointsCurvesAndMeshes(7, 6, 0));

            //now flip off the preview on one of the points
            //and ensure that the visualization updates without re-running
            var p1 = model.CurrentWorkspace.Nodes.First(x => x.GUID.ToString() == "a7c70c13-cc62-41a6-85ed-dc42e788181d");
            p1.UpdateValue(new UpdateValueParams("IsVisible", "false"));

            Assert.True(BackgroundPreviewGeometry.HasNumberOfPointsCurvesAndMeshes(7, 6, 0));
            Assert.AreEqual(1, BackgroundPreviewGeometry.NumberOfInvisiblePoints());

            // Now change the number of points
            var cbn =
                Model.CurrentWorkspace.Nodes.First(x => x.GUID.ToString() == "cbc582bf-1040-4184-9b28-2d8d5419e411") as CodeBlockNodeModel;
            Assert.NotNull(cbn);
            cbn.SetCodeContent("0..2", Model.CurrentWorkspace.ElementResolver);

            // Flip the point visibility back on and ensure the visualization returns
            p1.UpdateValue(new UpdateValueParams("IsVisible", "true"));

            // Ensure that the new visualization matches the updated values.
            Assert.True(BackgroundPreviewGeometry.HasNumberOfPointsCurvesAndMeshes(4, 3, 0));
            Assert.AreEqual(BackgroundPreviewGeometry.NumberOfInvisiblePoints(), 0);
        }

        #endregion

        #region workspace tests

        [Test]
        public void Workspace_Empty_NothingRenders()
        {
            Assert.True(BackgroundPreviewGeometry.HasNoUserCreatedModel3DObjects());
        }

        [Test]
        public void Workspace_Cleared_RenderingCleared()
        {
            var model = ViewModel.Model;

            OpenVisualizationTest("ASM_points.dyn");

            //ensure that we have some visualizations
            Assert.Greater(BackgroundPreviewGeometry.TotalPoints(), 0);

            //now clear the workspace
            model.ClearCurrentWorkspace();

            //ensure that we have no visualizations
            Assert.AreEqual(BackgroundPreviewGeometry.TotalPoints(), 0);
        }

        [Test]
        public void Workspace_Opened_RenderingCleared()
        {
            OpenVisualizationTest("ASM_points.dyn");

            // Ensure we have some geometry
            Assert.Greater(BackgroundPreviewGeometry.TotalPoints(), 0);

            // Open an empty file. This will test whether opening a
            // workspace causes any geometry to be left behind.

            OpenVisualizationTest("empty.dyn");

            Assert.AreEqual(BackgroundPreviewGeometry.TotalPoints(), 0);
        }

        [Test]
        public void Workspace_Open_RemembersPreviewSaveState()
        {
            OpenVisualizationTest("ASM_points_line_noPreview.dyn");

            //all nodes are set to not preview in the file
            //ensure that we have no visualizations
            Assert.AreEqual(BackgroundPreviewGeometry.TotalCurves(), 0);
        }

        #endregion

        #region geometry tests

        [Test]
        public void Geometry_Solids_Render()
        {
            OpenVisualizationTest("ASM_thicken.dyn");

            Assert.True(BackgroundPreviewGeometry.HasAnyMeshes());

            ViewModel.HomeSpace.HasUnsavedChanges = false;
        }

        [Test]
        public void Geometry_Surfaces_Render()
        {
            OpenVisualizationTest("ASM_cuboid.dyn");

            Assert.AreEqual(BackgroundPreviewGeometry.TotalMeshVerticesToRender(), 36);
        }

        [Test]
        public void Geometry_CoordinateSystems_Render()
        {
            OpenVisualizationTest("ASM_coordinateSystem.dyn");

            Assert.AreEqual(2, BackgroundPreviewGeometry.TotalCurveVerticesOfColor(new Color4(1f, 0f, 0f, 1f)));
            Assert.AreEqual(2, BackgroundPreviewGeometry.TotalCurveVerticesOfColor(new Color4(0f, 1f, 0f, 1f)));
            Assert.AreEqual(2, BackgroundPreviewGeometry.TotalCurveVerticesOfColor(new Color4(0f, 0f, 1f, 1f)));
        }

        [Test]
        public void Geometry_Planes_Render()
        {
            OpenVisualizationTest("Planes.dyn");

            var ws = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;

            var numberOfPlanesNode = ws.Nodes.FirstOrDefault(n => n.Name == "Number of Planes") as DoubleInput;
            Assert.NotNull(numberOfPlanesNode);

            var numberOfPlanes = int.Parse(numberOfPlanesNode.Value);
            var numberOfTrisPerPlane = 2;
            var numberOfVertsPerTri = 3;

            // 5 planes, each with two triangles:
            // 30 mesh vertices
            //ensure that the number of visualizations matches the
            //number of pieces of geometry in the collection
            Assert.AreEqual(numberOfPlanes * numberOfVertsPerTri * numberOfTrisPerPlane,
                BackgroundPreviewGeometry.TotalMeshVerticesToRender());

            var testColor = new Color4(0, 0, 0, 10.0f / 255.0f);
            Assert.True(BackgroundPreviewGeometry.HasMeshVerticesAllOfColor(testColor));

            // Increase the number of planes
            numberOfPlanes = numberOfPlanes + 5;
            numberOfPlanesNode.Value = numberOfPlanes.ToString();
            Assert.AreEqual(numberOfPlanes * numberOfVertsPerTri * numberOfTrisPerPlane,
                BackgroundPreviewGeometry.TotalMeshVerticesToRender());
        }

        #endregion

        #region watch 3d tests

        [Test]
        [Category("UnitTests")]
        public void Watch3D_Reopened_SizeRemainsTheSame()
        {
            var random = new Random();
            var original = new Watch3D();

            // Update the original node instance.
            var width = original.Width * (1.0 + random.NextDouble());
            var height = original.Height * (1.0 + random.NextDouble());
            original.SetSize(Math.Floor(width), Math.Floor(height));

            var vmParams = new Watch3DViewModelStartupParams(ViewModel.Model);
            var vm1 = new HelixWatch3DNodeViewModel(original, vmParams);
            var cam = vm1.Camera;

            cam.Position = new Point3D(10, 20, 30);
            cam.LookDirection = new Vector3D(15, 25, 35);

            // Ensure the serialization survives through file, undo, and copy.
            var document = new XmlDocument();
            var fileElement = original.Serialize(document, SaveContext.Save);
            var undoElement = original.Serialize(document, SaveContext.Undo);
            var copyElement = original.Serialize(document, SaveContext.Copy);

            // Duplicate the node in various save context.
            var nodeFromFile = new Watch3D();
            var vmFile = new HelixWatch3DNodeViewModel(nodeFromFile, vmParams);

            var nodeFromUndo = new Watch3D();
            var vmUndo = new HelixWatch3DNodeViewModel(nodeFromUndo, vmParams);

            var nodeFromCopy = new Watch3D();
            var vmCopy = new HelixWatch3DNodeViewModel(nodeFromCopy, vmParams);

            nodeFromFile.Deserialize(fileElement, SaveContext.Save);
            nodeFromUndo.Deserialize(undoElement, SaveContext.Undo);
            nodeFromCopy.Deserialize(copyElement, SaveContext.Copy);

            var newCam = vmFile.Camera;

            // Making sure we have properties preserved through file operation.
            Assert.AreEqual(original.WatchWidth, nodeFromFile.WatchWidth);
            Assert.AreEqual(original.WatchHeight, nodeFromFile.WatchHeight);
            Assert.AreEqual(cam.Position.X, newCam.Position.X);
            Assert.AreEqual(cam.Position.Y, newCam.Position.Y);
            Assert.AreEqual(cam.Position.Z, newCam.Position.Z);
            Assert.AreEqual(cam.LookDirection.X, newCam.LookDirection.X);
            Assert.AreEqual(cam.LookDirection.Y, newCam.LookDirection.Y);
            Assert.AreEqual(cam.LookDirection.Z, newCam.LookDirection.Z);

            newCam = vmUndo.Camera;

            // Making sure we have properties preserved through undo operation.
            Assert.AreEqual(original.WatchWidth, nodeFromUndo.WatchWidth);
            Assert.AreEqual(original.WatchHeight, nodeFromUndo.WatchHeight);
            Assert.AreEqual(cam.Position.X, newCam.Position.X);
            Assert.AreEqual(cam.Position.Y, newCam.Position.Y);
            Assert.AreEqual(cam.Position.Z, newCam.Position.Z);
            Assert.AreEqual(cam.LookDirection.X, newCam.LookDirection.X);
            Assert.AreEqual(cam.LookDirection.Y, newCam.LookDirection.Y);
            Assert.AreEqual(cam.LookDirection.Z, newCam.LookDirection.Z);

            newCam = vmCopy.Camera;

            // Making sure we have properties preserved through copy operation.
            Assert.AreEqual(original.WatchWidth, nodeFromCopy.WatchWidth);
            Assert.AreEqual(original.WatchHeight, nodeFromCopy.WatchHeight);
            Assert.AreEqual(cam.Position.X, newCam.Position.X);
            Assert.AreEqual(cam.Position.Y, newCam.Position.Y);
            Assert.AreEqual(cam.Position.Z, newCam.Position.Z);
            Assert.AreEqual(cam.LookDirection.X, newCam.LookDirection.X);
            Assert.AreEqual(cam.LookDirection.Y, newCam.LookDirection.Y);
            Assert.AreEqual(cam.LookDirection.Z, newCam.LookDirection.Z);
        }

        [Test]
        public void Watch3D_SwitchWorkspaceType_BackgroundColorIsCorrect()
        {
            CustomNodeInfo info;

            var customNodePath = Path.Combine(
                GetTestDirectory(ExecutingDirectory),
                @"core\visualization\Points.dyf");

            Assert.IsTrue(
                ViewModel.Model.CustomNodeManager.AddUninitializedCustomNode(
                    customNodePath,
                    true,
                    out info));

            OpenVisualizationTest("ASM_customNode.dyn");

            var ws = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;

            var homeColor = (Color)SharedDictionaryManager.DynamoColorsAndBrushesDictionary["WorkspaceBackgroundHome"];

            Assert.AreEqual(BackgroundPreview.watch_view.BackgroundColor, homeColor);

            OpenVisualizationTest("Points.dyf");

            var customColor = (Color)SharedDictionaryManager.DynamoColorsAndBrushesDictionary["WorkspaceBackgroundCustom"];

            Assert.AreEqual(BackgroundPreview.watch_view.BackgroundColor, customColor);
        }

        [Test]
        public void Watch3D_FirstRun()
        {
            OpenVisualizationTest("FirstRunWatch3D.dyn");

            var view = FindFirstWatch3DNodeView();
            var vm = view.ViewModel as HelixWatch3DNodeViewModel;

            Assert.AreEqual(4, vm.SceneItems.Count());
        }

        [Test]
        public void Watch3D_Disconnect_Reconnect_CorrectRenderings()
        {
            OpenVisualizationTest("ASM_points_line.dyn");

            var ws = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;

            var watch3DNode = ws.FirstNodeFromWorkspace<Watch3D>();
            var totalPointsInView = BackgroundPreviewGeometry.TotalPoints();
            Assert.Greater(totalPointsInView, 3);

            // Disconnect the port coming into the watch3d node.
            var connector = watch3DNode.InPorts[0].Connectors.First();
            watch3DNode.InPorts[0].Connectors.Remove(connector);

            // Three items, the grid, the axes and the headlight will remain.
            var view = FindFirstWatch3DNodeView();
            Assert.AreEqual(3, ((HelixWatch3DViewModel)view.DataContext).Element3DDictionary.Count());

            var linesNode = ws.Nodes.First(n => n.GUID.ToString() == "7c1cecee-43ed-43b5-a4bb-5f71c50341b2");

            var cmd1 = new DynamoModel.MakeConnectionCommand(linesNode.GUID.ToString(), 0, PortType.Output,
                DynamoModel.MakeConnectionCommand.Mode.Begin);
            var cmd2 = new DynamoModel.MakeConnectionCommand(watch3DNode.GUID.ToString(), 0, PortType.Input,
                DynamoModel.MakeConnectionCommand.Mode.End);

            ViewModel.Model.ExecuteCommand(cmd1);
            ViewModel.Model.ExecuteCommand(cmd2);

            // View contains 3 default items and a collection of lines from the node connected to the Watch3D node
            Assert.AreEqual(4, ((HelixWatch3DViewModel)view.DataContext).Element3DDictionary.Count());
        }

        [Test]
        public void Watch3D_MultipleInPorts()
        {
            OpenVisualizationTest("ASM_Watch3D_MultipleInPorts.dyn");

            var ws = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;
            var watch3DNode = ws.FirstNodeFromWorkspace<Watch3D>();

            Assert.AreEqual(watch3DNode.InPorts.Count, 4);

            var view = FindFirstWatch3DNodeView();

            Assert.AreEqual(((HelixWatch3DViewModel)view.DataContext).Element3DDictionary.Values.TotalPoints(), 2);
        }

        [Test]
        public void HelixWatch3dViewModel_HeadLight_Camera_HaveSameLookVector()
        {
            var bPreviewVm = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;
            var camdir = bPreviewVm.Camera.LookDirection;
            var headlight = bPreviewVm.SceneItems.Where(x => x.Name.ToLower().Contains("headlight")).FirstOrDefault();
            var headlightDir = (headlight as DirectionalLight3D).Direction;
            Assert.AreEqual(camdir, headlightDir);

            //move the camera
            bPreviewVm.Camera.LookDirection = new Vector3D(5,5,5);
            //assert they match
            headlightDir = (headlight as DirectionalLight3D).Direction;
            Assert.AreEqual(new Vector3D(5, 5, 5), headlightDir);

        }

        [Test]
        public void HelixWatch3DViewModel_DisableGrid_GridDoesNotDraw()
        {
            var bPreviewVm = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;
            Assert.IsNotNull(bPreviewVm, "HelixWatch3D has not been loaded");
            bPreviewVm.Active = true;
            bPreviewVm.IsGridVisible = false;

            // check if grid has not redraw
            Assert.IsTrue(bPreviewVm.Active, "Background has become inactive");
            Assert.IsFalse(bPreviewVm.IsGridVisible, "Background grid has not been hidden");
            var grid = bPreviewVm.Element3DDictionary[HelixWatch3DViewModel.DefaultGridName];
            Assert.AreEqual(Visibility.Hidden, grid.Visibility, "Background grid has not been hidden");
        }

        [Test]
        public void HelixWatch3DViewModel_OpenFileWithGridDisabled_GridDoesNotDraw()
        {
            HelixWatch3DViewModel_DisableGrid_GridDoesNotDraw();

            OpenVisualizationTest("CBN.dyn");

            // check if grid has not redraw after opening a file
            var bPreviewVm = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;
            Assert.IsTrue(bPreviewVm.Active, "Background has become inactive");
            Assert.IsFalse(bPreviewVm.IsGridVisible, "Background grid has become visible");
            var grid = bPreviewVm.Element3DDictionary[HelixWatch3DViewModel.DefaultGridName];
            Assert.AreEqual(Visibility.Hidden, grid.Visibility, "Background grid has become visible");
        }

        [Test]
        public void HelixWatch3DViewModel_OpenFileWithGridDisabled_EnableGrid_GridDraws()
        {
            HelixWatch3DViewModel_OpenFileWithGridDisabled_GridDoesNotDraw();

            // turn on grid
            ViewModel.ToggleBackgroundGridVisibilityCommand.Execute(null);

            // check if grid has appeared
            var bPreviewVm = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;
            Assert.IsTrue(bPreviewVm.Active, "Background has become inactive");
            Assert.IsTrue(bPreviewVm.IsGridVisible, "Background grid has not appeared");
            var grid = bPreviewVm.Element3DDictionary[HelixWatch3DViewModel.DefaultGridName];
            Assert.AreEqual(Visibility.Visible, grid.Visibility, "Background grid has not appeared");
        }

        [Test]
        public void HelixWatch3DViewModel_DisableGrid_AxesNotVisible()
        {
            var bPreviewVm = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;
            var grid = bPreviewVm.Element3DDictionary[HelixWatch3DViewModel.DefaultGridName];

            Assert.IsNotNull(bPreviewVm, "HelixWatch3D has not been loaded");

            // Ensure background grid and axes are enabled and check effects
            bPreviewVm.IsGridVisible = true;
            Assert.IsTrue(grid.Visibility == Visibility.Visible, "Background grid has not been drawn");
            Assert.IsTrue(bPreviewVm.IsAxesVisible, "Axes have not been drawn");

            // Disable background grid and axes and check effects
            bPreviewVm.IsGridVisible = false;          
            Assert.IsTrue(grid.Visibility == Visibility.Hidden, "Background grid has not been hidden");
            Assert.IsFalse(bPreviewVm.IsAxesVisible, "Axes have not been hidden");

            // Re-enable background grid and axes and check effects
            bPreviewVm.IsGridVisible = true;
            Assert.IsTrue(grid.Visibility == Visibility.Visible, "Background grid has not been re-drawn");
            Assert.IsTrue(bPreviewVm.IsAxesVisible, "Axes have not been re-drawn");
        }

        [Test]
        public void HelixWatch3DViewModel_ChangeBackgroundVisibility_CanNavigateButtonsAreCorrect()
        {
            var bPreviewVm = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;
            Assert.IsNotNull(bPreviewVm, "HelixWatch3D has not been loaded");
            bPreviewVm.Active = false;

            Assert.IsFalse(bPreviewVm.Active, "Background has not been turned off");
            var currentWorkspace = View.WorkspaceTabs.ChildrenOfType<WorkspaceView>().First();
            Assert.AreEqual(Visibility.Hidden, currentWorkspace.statusBarPanel.Visibility, "Navigation buttons were not hidden");

            // turn on background
            ViewModel.ToggleFullscreenWatchShowingCommand.Execute(null);

            Assert.IsTrue(bPreviewVm.Active, "Background has not been turned on");
            Assert.AreEqual(Visibility.Visible, currentWorkspace.statusBarPanel.Visibility, "Navigation buttons did not appear");
        }


        [Test]
        public void HelixWatch3DViewModel_HasRenderedGeometryTest()
        {
            var bPreviewVm = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;

            RunCurrentModel();
            DispatcherUtil.DoEvents();

            Assert.IsNotNull(bPreviewVm, "HelixWatch3D has not been loaded");
            Assert.False(bPreviewVm.HasRenderedGeometry);

            OpenVisualizationTest("ASM_points.dyn");

            RunCurrentModel();
            DispatcherUtil.DoEvents();

            Assert.True(bPreviewVm.HasRenderedGeometry);
        }
        #endregion

        #region dynamo view tests

        [Test]
        public void ViewSettings_ShowEdges_Toggled_GeometryIsCorrect()
        {
            OpenVisualizationTest("ASM_cuboid.dyn");

            var ws = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;

            ViewModel.RenderPackageFactoryViewModel.ShowEdges = false;
            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalCurves());

            ViewModel.RenderPackageFactoryViewModel.ShowEdges = true;
            Assert.AreEqual(12, BackgroundPreviewGeometry.TotalCurves());

            ViewModel.RenderPackageFactoryViewModel.ShowEdges = false;
            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalCurves());
        }

        #endregion

        [Test]
        public void Python_CreatesVisualizations()
        {
            OpenVisualizationTest("ASM_python.dyn");

            //total points are the two strips of points at the top and
            //bottom of the mesh, duplicated 11x2x2 plus the one mesh
            Assert.AreEqual(1000, BackgroundPreviewGeometry.TotalPoints());
            //because verts for cuboids are instanced, we only need to render 36 verts.
            Assert.AreEqual(36, BackgroundPreviewGeometry.TotalMeshVerticesToRender());
            Assert.AreEqual(1000, BackgroundPreviewGeometry.TotalMeshInstancesToRender());
        }

        [Test]
        public void Display_FrozenNode_HasTransparentMesh()
        {
            OpenVisualizationTest("Display.ByGeometryColor.dyn");
            RunCurrentModel();
            Assert.AreEqual(4, BackgroundPreviewGeometry.Count());
            DispatcherUtil.DoEvents();
            var dynGeometry = BackgroundPreviewGeometry.OfType<DynamoGeometryModel3D>();
            Assert.IsFalse((dynGeometry.FirstOrDefault().SceneNode.RenderCore as DynamoGeometryMeshCore).dataCore.IsFrozenData);
            // Freeze the ByGeometryColor node and check the frozen flag.
            Model.CurrentWorkspace.Nodes.Where(x => x.Name.Contains("ByGeometryColor")).FirstOrDefault().IsFrozen = true;
            DispatcherUtil.DoEvents();
            Assert.IsTrue((dynGeometry.FirstOrDefault().SceneNode.RenderCore as DynamoGeometryMeshCore).dataCore.IsFrozenData);
        }

        [Test]
        public void WhenFrozenNodeIsDeletedThenItsGeometryIsCleared()
        {
            // Arrange: open a graph with mesh geometry, run it, freeze a node
            OpenVisualizationTest("Display.ByGeometryColor.dyn");
            RunCurrentModel();
            Assert.Greater(BackgroundPreviewGeometry.TotalMeshes(), 0);

            var nodeToDelete = Model.CurrentWorkspace.Nodes
                .First(x => x.Name.Contains("ByGeometryColor"));
            nodeToDelete.IsFrozen = true;
            DispatcherUtil.DoEvents();

            // Act: delete the frozen node
            Model.DeleteModelInternal(new List<ModelBase> { nodeToDelete });
            DispatcherUtil.DoEvents();

            // Assert: geometry must be cleared despite the node having been frozen
            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalMeshes());
        }

       [Test]
        public void Display_ByGeometryColor_HasColoredMesh()
        {
            OpenVisualizationTest("Display.ByGeometryColor.dyn");
            RunCurrentModel();

            Assert.AreEqual(4, BackgroundPreviewGeometry.Count());
            // Check if there is any vertices matching color "Color.ByARGB(255,255,0,255)
            Assert.True(BackgroundPreviewGeometry.HasAnyMeshVerticesOfColor(new Color4(new Color3(1.0f, 0, 1.0f))));

            // These checks are more specific to this test
            // Expecting 36 color definitions for vertices in the Dynamo Geometry
            var dynGeometry = BackgroundPreviewGeometry.OfType<DynamoGeometryModel3D>().FirstOrDefault();
            var numberOfColors = dynGeometry.Geometry.Colors.Count;
            Assert.AreEqual(36, numberOfColors);

            // Expecting they are all the same solid color assigning as a result
            //  of DesignScript "Color.ByARGB(255,255,0,255);"
            Assert.AreEqual(true, dynGeometry.Geometry.Colors.All(color => color.Alpha == 1));
            Assert.AreEqual(true, dynGeometry.Geometry.Colors.All(color => color.Red == 1));
            Assert.AreEqual(true, dynGeometry.Geometry.Colors.All(color => color.Green == 0));
            Assert.AreEqual(true, dynGeometry.Geometry.Colors.All(color => color.Blue == 1));
        }

        [Test]
        public void Display_Geometry_Labels()
        {
            OpenVisualizationTest("Labels.dyn");
            var ws = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;

            RunCurrentModel();

            // This is the node, for which we would display the Labels in the preview geometry.
            var codeBlockGUID = "fdec3b9b-56ae-4d01-85c2-47b8425e3130";
            NodeModel codeBlockNodeModel = ws.Nodes.Where(node => node.GUID.ToString() == codeBlockGUID).FirstOrDefault();

            // The Key to identify the Label's geometry object from Model3DDictionary.
            var labelKey = codeBlockNodeModel.AstIdentifierForPreview + ":text";

            var helix = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;

            // By default the DisplayLabels for the code block node is set to false,
            // so the Model3DDictionary wouldn't have the geometry object corresponding to the Labels.
            var geometryHasLabels = helix.Element3DDictionary.ContainsKey(labelKey);
            Assert.IsFalse(geometryHasLabels);

            // We set the DisplayLabels to true to view the Labels in the preview geometry.
            codeBlockNodeModel.DisplayLabels = true;

            // Now the Labels are shown in the preview geometry.
            // The code block node has 64 points, so there should be 64 labels.
            var geometryWithLabels = (helix.Element3DDictionary[labelKey] as GeometryModel3D).Geometry as BillboardText3D;
            Assert.AreEqual(64, geometryWithLabels.TextInfo.Count);

            // Clicking on a single value from the output of the watch node
            // should show only one label corresponding to that value.
            var nodeView = View.ChildrenOfType<NodeView>().First(nv => nv.ViewModel.Name == "Watch");
            var treeViewItem = nodeView.ChildOfType<TreeViewItem>();

            var indexes = new[] { 0, 0, 1 };
            foreach (var index in indexes)
            {
                treeViewItem = treeViewItem.ChildrenOfType<TreeViewItem>().ElementAt(index);
            }

            View.Dispatcher.Invoke(() =>
            {
                treeViewItem.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                {
                    RoutedEvent = Mouse.MouseUpEvent
                });
            });

            DispatcherUtil.DoEvents();

            // The value selected is x:0, y:0 and z:1,
            // so the label that is shown should be [0,0,1].
            var geometry = (helix.Element3DDictionary[labelKey] as GeometryModel3D).Geometry as BillboardText3D;
            Assert.AreEqual(1, geometry.TextInfo.Count);
            Assert.AreEqual("[0,0,1]", geometry.TextInfo[0].Text);
        }

        [Test]
        // This test will select a sphere object 30 times from a list of sphere's, to display
        // the corresponding label for that sphere object. After the Helix update, this workflow was causing
        // delays and would cause dynamo to hang. The fix was added in this PR: https://github.com/DynamoDS/Dynamo/pull/10399
        // Before the fix, this test would take around 5 mins to finish but now this test finishes in just 20 secs.
        public void PerformanceTestOnLabelsAfterHelixUpgrade()
        {
            System.DateTime startTime = System.DateTime.Now;
            OpenVisualizationTest("PerformanceTestOnLabelsAfterHelixUpgrade.dyn");
            var ws = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;

            RunCurrentModel();

            var codeBlockGUID = "07b8781c-8f73-4721-b0e5-d86b8484ca97";
            NodeModel codeBlockNodeModel = ws.Nodes.Where(node => node.GUID.ToString() == codeBlockGUID).FirstOrDefault();

            // The Key to identify the Label's geometry object from Model3DDictionary.
            var labelKey = codeBlockNodeModel.AstIdentifierForPreview + ":text";

            var helix = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;

            // Clicking on a single value from the output of the watch node
            // should show only one label corresponding to that value.
            var nodeView = View.ChildrenOfType<NodeView>().First(nv => nv.ViewModel.Name == "Watch");
            var parentTreeViewItem = nodeView.ChildOfType<TreeViewItem>();

            // Selecting a sphere object 70 different times to render new labels again.
            for (int i = 0; i < 30; i++)
            {

                var itemIndex = i % 10;
                var treeViewItem = parentTreeViewItem.ChildrenOfType<TreeViewItem>().ElementAt(itemIndex);

                View.Dispatcher.Invoke(() =>
                {
                    treeViewItem.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                    {
                        RoutedEvent = Mouse.MouseUpEvent
                    });
                });

                DispatcherUtil.DoEvents();

                var geometry = (helix.Element3DDictionary[labelKey] as GeometryModel3D).Geometry as BillboardText3D;
                Assert.AreEqual(1, geometry.TextInfo.Count);
                Assert.AreEqual("[" + itemIndex + "]", geometry.TextInfo[0].Text);
            }
            System.DateTime endTime = System.DateTime.Now;
            var totalExecutionTime = (endTime - startTime).TotalSeconds;
            Assert.LessOrEqual(totalExecutionTime, 20);
        }

        [Test]
        public void Display_BySurfaceColors_HasColoredMesh()
        {
            OpenVisualizationTest("Display.BySurfaceColors.dyn");
            RunCurrentModel();
            DispatcherUtil.DoEvents();
            Assert.AreEqual(4, BackgroundPreviewGeometry.Count());
            Assert.True(BackgroundPreviewGeometry.HasAnyColorMappedMeshes());

            // These checks are more specific to this test
            // Expecting 6 color definitions for vertices in the DynamoGeometry
            var dynGeometry = BackgroundPreviewGeometry.OfType<DynamoGeometryModel3D>().FirstOrDefault();
            var numberOfColors = dynGeometry.Geometry.Colors.Count;
            Assert.AreEqual(6, numberOfColors);
            //decompress the texture to get the width
            var width = new Bitmap(((PhongMaterial)dynGeometry.Material).DiffuseMap.Load().Texture).Width;
            Assert.AreEqual(52, width);
        }


        [Test]
        public void Display_MultipleTextureMaps_HasUniqueMeshsAndCorrectPerSurface()
        {
            OpenVisualizationTest("Display.MultipleTextureMaps.dyn");
            RunCurrentModel();
            DispatcherUtil.DoEvents();
            Assert.AreEqual(6, BackgroundPreviewGeometry.Count());
            Assert.True(BackgroundPreviewGeometry.HasAnyColorMappedMeshes());
            Assert.AreEqual(3, BackgroundPreviewGeometry.NumberOfVisibleMeshes());

            var meshes = BackgroundPreviewGeometry.Meshes().ToList();

            var mesh1 = meshes[0];

            // Expecting 6 color definitions for vertices in the DynamoGeometry
            Assert.AreEqual(6, mesh1.Geometry.Colors.Count);
            //decompress the texture to get the width
            var width1 = new Bitmap(((PhongMaterial)mesh1.Material).DiffuseMap.Load().Texture).Width;
            Assert.AreEqual(5, width1);

            var mesh2 = meshes[1];

            // Expecting 6 color definitions for vertices in the DynamoGeometry
            Assert.AreEqual(6, mesh2.Geometry.Colors.Count);
            //decompress the texture to get the width
            var width2 = new Bitmap(((PhongMaterial)mesh2.Material).DiffuseMap.Load().Texture).Width;
            Assert.AreEqual(9, width2);

            //Mesh 3 is has no texture map
            var mesh3 = meshes[2];

            Assert.IsTrue(((PhongMaterial)mesh3.Material).DiffuseMap == null);
        }

        [Test]
        public void Display_HasOneGeometryEntityInBackgroundPreviewPerNode()
        {
            OpenVisualizationTest("Display.OneGeometryPerNode.dyn");
            RunCurrentModel();
            DispatcherUtil.DoEvents();
            Assert.AreEqual(6, BackgroundPreviewGeometry.Count());

            Assert.AreEqual(1, BackgroundPreviewGeometry.NumberOfVisibleMeshes());

            Assert.AreEqual(1, BackgroundPreviewGeometry.NumberOfVisibleCurves());

            Assert.AreEqual(1, BackgroundPreviewGeometry.NumberOfVisiblePoints());
        }

        [Test]
        public void TurnGlobalPreviewOnAndOff()
        {
            var testDirectory = GetTestDirectory(ExecutingDirectory);
            var openPath = Path.Combine(testDirectory, @"core\visualization\PreviewGlobal.dyn");
            ViewModel.OpenCommand.Execute(openPath);

            var workspace = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;
            workspace.RunSettings.RunType = RunType.Automatic;

            // Identifiers for all nodes in the workspace.
            var nodeIds = new[]
            {
                Guid.Parse("0750d269-26f3-47d7-bb25-79c762a540ff"), // point0 ( visible )
                Guid.Parse("33b03fa4-50e7-4d08-a5d8-ae7f168c2624"), // point1 ( invisible )
                Guid.Parse("fa226a63-1a31-4f13-8b93-1286dac2c695"), // point2 ( visible )
                Guid.Parse("e7b0f340-a0bc-46b2-a05d-7dd71c72e27c"), // originCodeBlock (visible)
            };

            // Ensure we do have all the nodes we expected here.
            var nodes = nodeIds.Select(workspace.NodeFromWorkspace).ToList();
            Assert.IsFalse(nodes.Any(n => n == null)); // Nothing should be null.

            // Ensure that the initial visibility is correct
            Assert.IsTrue(nodes.Select(n => n.IsVisible).SequenceEqual(new[]
            {
                true, false, true, true
            }));
            // Ensure that visualizations match our expectations
            Assert.AreEqual(2, BackgroundPreviewGeometry.TotalPoints());

            // Now turn off the preview of all the nodes
            ViewModel.CurrentSpaceViewModel.SelectAllCommand.Execute(null);
            ViewModel.CurrentSpaceViewModel.ShowHideAllGeometryPreviewCommand.Execute("false");

            // Check that all node visibility is off and nothing is shown
            Assert.IsTrue(nodes.Select(n => n.IsVisible).SequenceEqual(new[]
            {
                false, false, false, false
            }));
            Assert.AreEqual(2, BackgroundPreviewGeometry.NumberOfInvisiblePoints());// There should be no point left.

            // Now turn on the preview of all the nodes
            ViewModel.CurrentSpaceViewModel.SelectAllCommand.Execute(null);
            ViewModel.CurrentSpaceViewModel.ShowHideAllGeometryPreviewCommand.Execute("true");
            Assert.AreEqual(3, BackgroundPreviewGeometry.TotalPoints());
        }

        [Test]
        public void SettingGlobalLacingStrategy()
        {
            var testDirectory = GetTestDirectory(ExecutingDirectory);
            var openPath = Path.Combine(testDirectory, @"core\visualization\LacingStrategyGlobal.dyn");
            ViewModel.OpenCommand.Execute(openPath);

            var workspace = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;
            workspace.RunSettings.RunType = RunType.Automatic;

            // Identifiers for all nodes in the workspace.
            var nodeIds = new[]
            {
                Guid.Parse("0750d269-26f3-47d7-bb25-79c762a540ff"), // point0
                Guid.Parse("33b03fa4-50e7-4d08-a5d8-ae7f168c2624"), // point1
                Guid.Parse("fa226a63-1a31-4f13-8b93-1286dac2c695"), // point2
                Guid.Parse("e7b0f340-a0bc-46b2-a05d-7dd71c72e27c"), // arrays codeblock [1..5] and [11..12]
            };

            // Ensure we do have all the nodes we expected here.
            var nodes = nodeIds.Select(workspace.NodeFromWorkspace).ToList();
            Assert.IsFalse(nodes.Any(n => n == null)); // Nothing should be null.

            // Ensure that visualizations match our expectations
            // Initially, all nodes has shortest lacing strategy
            // 5 points for point0 node, 2 points for point1 and point2 node
            Assert.AreEqual(9, BackgroundPreviewGeometry.TotalPoints());

            // Modify lacing strategy to Longest
            ViewModel.CurrentSpaceViewModel.SelectAllCommand.Execute(null);
            ViewModel.CurrentSpaceViewModel.SetArgumentLacingCommand.Execute(LacingStrategy.Longest.ToString());

            Assert.AreEqual(12, BackgroundPreviewGeometry.TotalPoints());

            // Modify lacing strategy to Auto
            ViewModel.CurrentSpaceViewModel.SelectAllCommand.Execute(null);
            ViewModel.CurrentSpaceViewModel.SetArgumentLacingCommand.Execute(LacingStrategy.Auto.ToString());

            Assert.AreEqual(9, BackgroundPreviewGeometry.TotalPoints());

            // Modify lacing strategy to CrossProduct
            ViewModel.CurrentSpaceViewModel.SelectAllCommand.Execute(null);
            ViewModel.CurrentSpaceViewModel.SetArgumentLacingCommand.Execute(LacingStrategy.CrossProduct.ToString());

            Assert.AreEqual(17, BackgroundPreviewGeometry.TotalPoints());

            // Change lacing back to Shortest
            ViewModel.CurrentSpaceViewModel.SelectAllCommand.Execute(null);
            ViewModel.CurrentSpaceViewModel.SetArgumentLacingCommand.Execute(LacingStrategy.Shortest.ToString());
            Assert.AreEqual(9, BackgroundPreviewGeometry.TotalPoints());
        }

        [Test]
        [Category("RegressionTests")]
        public void TypedIdentifierInCodeBlockNode()
        {
            // Regression test for MAGN-7518 that expression "x : Point = Point.ByCoordinate()" in CBN
            // doesn't generate background preview.
            OpenVisualizationTest("TypedIdentifierInCBN.dyn");
            Assert.AreEqual(2, BackgroundPreviewGeometry.TotalPoints());
        }

        [Test]
        [Category("RegressionTests")]
        public void Switch3DBackgroundPreview()
        {
            // Regression test for MAGN-9140 that all geometries that created
            // when the background preview is off should display when the
            // background preview is switched to on.
            ViewModel.Watch3DViewModels.First().Active = false;
            OpenVisualizationTest("OnePoint.dyn");
            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalPoints());
            ViewModel.Watch3DViewModels.First().Active = true;
            Assert.AreEqual(1, BackgroundPreviewGeometry.TotalPoints());
        }

        [Test]
        [Category("RegressionTests")]
        public void MAGN9434_DeleteCodeBlockNode()
        {
            OpenVisualizationTest("CreatePoint.dyn");
            Assert.AreEqual(1, BackgroundPreviewGeometry.TotalPoints());
            var codeBlockNode = ViewModel.CurrentSpace.NodeFromWorkspace<CodeBlockNodeModel>(Guid.Parse("7883d92a-ef8b-4e05-8c7d-46cfc627c994"));

            var command = new DynamoModel.UpdateModelValueCommand(Guid.Empty, codeBlockNode.GUID, "Code", "p2 = Point.ByCoordinates();");
            ViewModel.Model.ExecuteCommand(command);
            Assert.AreEqual(1, BackgroundPreviewGeometry.TotalPoints());

            var deleteCommand = new DynamoModel.DeleteModelCommand(codeBlockNode.GUID);
            ViewModel.Model.ExecuteCommand(deleteCommand);
            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalPoints());
        }

        [Test]
        [Category("RegressionTests")]
        public void MAGN9434_DisablePreview()
        {
            OpenVisualizationTest("CreatePoint.dyn");
            Assert.AreEqual(1, BackgroundPreviewGeometry.TotalPoints());
            var codeBlockNode = ViewModel.CurrentSpace.NodeFromWorkspace<CodeBlockNodeModel>(Guid.Parse("7883d92a-ef8b-4e05-8c7d-46cfc627c994"));

            var command = new DynamoModel.UpdateModelValueCommand(Guid.Empty, codeBlockNode.GUID, "Code", "p2 = Point.ByCoordinates();");
            ViewModel.Model.ExecuteCommand(command);
            Assert.AreEqual(1, BackgroundPreviewGeometry.TotalPoints());

            var disableCommand = new DynamoModel.UpdateModelValueCommand(Guid.Empty, codeBlockNode.GUID, "IsVisible", "false");
            ViewModel.Model.ExecuteCommand(disableCommand);
            Assert.AreEqual(0, BackgroundPreviewGeometry.TotalPoints() - BackgroundPreviewGeometry.NumberOfInvisiblePoints());
        }

        [Test]
        [Category("RegressionTests")]
        public void CanTagGeometryWhenClickingSingleItemInPreviewBubble()
        {
            tagGeometryWhenClickingItem(new[] {0, 0}, 1, "Point.ByCoordinates",
                n => n.ViewModel.NodeModel, true);
        }

        [Test]
        [Category("RegressionTests")]
        public void CanTagGeometryWhenClickingArrayItemInPreviewBubble()
        {
            tagGeometryWhenClickingItem(new[] {0}, 11, "Point.ByCoordinates",
                n => n.ViewModel.NodeModel, true);
        }

        [Test]
        [Category("RegressionTests")]
        public void CanTagGeometryWhenClickingSingleItemInWatchNode()
        {
            tagGeometryWhenClickingItem(new[] { 0, 0 }, 1, "Watch",
                n => n.ViewModel.NodeModel.InPorts[0].Connectors[0].Start.Owner);
        }

        [Test]
        [Category("RegressionTests")]
        public void CanTagGeometryWhenClickingArrayItemInWatchNode()
        {
            tagGeometryWhenClickingItem(new[] { 0 }, 11, "Watch",
                n => n.ViewModel.NodeModel.InPorts[0].Connectors[0].Start.Owner);
        }

        [Test]
        [Category("RegressionTests")]
        public void AggregateRenderPackagesDoesntMutateRenderPackage()
        {
            // Regression test for DYN-5329:
            // HelixWatch3DViewModel.AggregateRenderPackages event handler shouldn't mutate render packages.

            OpenVisualizationTest("MultipleTextureMaps.dyn");

            var output = ViewModel.CurrentSpace.NodeFromWorkspace<CreateList>(Guid.Parse("04fcc9b7f80b43c99923b0dac8930e77"));

            output.RenderPackagesUpdated += TestRenderPackageUpdate;

            var factory = new HelixRenderPackageFactory();
            factory.TessellationParameters.UseRenderInstancing = true;

            output.RequestVisualUpdateAsync(ViewModel.Model.Scheduler, ViewModel.Model.EngineController, factory, true);
        }

        private void TestRenderPackageUpdate(NodeModel nodeModel, RenderPackageCache renderPackages) {
            nodeModel.RenderPackagesUpdated -= TestRenderPackageUpdate;

            if (renderPackages.Packages.FirstOrDefault() is HelixRenderPackage package)
            {
                // The graph output contains 168 mesh vertices.
                // Before DYN-5329 we removed the parts of the mesh containing multiple texture maps after adding them to the scene.
                Assert.AreEqual(168, package.Mesh.Positions.Count);
            } else
            {
                throw new Exception("Could not find HelixRenderPackage?");
            }
        }

        private void tagGeometryWhenClickingItem(int[] indexes, int expectedNumberOfLabels,
            string nodeName, Func<NodeView,NodeModel> getGeometryOwnerNode, bool expandPreviewBubble = false)
        {
            OpenVisualizationTest("MAGN_3815.dyn");
            RunCurrentModel();
            Assert.AreEqual(3, Model.CurrentWorkspace.Nodes.Count());
            var nodeView = View.ChildrenOfType<NodeView>().First(nv => nv.ViewModel.Name == nodeName);
            Assert.IsNotNull(nodeView, "NodeView has not been found by given name: " + nodeName);

            if (expandPreviewBubble)
            {
                nodeView.PreviewControl.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                View.Dispatcher.Invoke(() =>
                {
                    nodeView.PreviewControl.BindToDataSource();
                    nodeView.PreviewControl.TransitionToState(Dynamo.UI.Controls.PreviewControl.State.Condensed);
                    nodeView.PreviewControl.TransitionToState(Dynamo.UI.Controls.PreviewControl.State.Expanded);
                });

                DispatcherUtil.DoEvents();
            }

            var treeViewItem = nodeView.ChildOfType<TreeViewItem>();
            // find TreeViewItem by given index in multi-dimensional array
            foreach (var index in indexes)
            {
                treeViewItem = treeViewItem.ChildrenOfType<TreeViewItem>().ElementAt(index);
            }
            // click on the found TreeViewItem
            View.Dispatcher.Invoke(() =>
            {
                treeViewItem.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                {
                    RoutedEvent = Mouse.MouseUpEvent
                });
            });

            DispatcherUtil.DoEvents();


            // check if label has been added to corresponding geometry
            var helix = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;
            var labelKey = getGeometryOwnerNode(nodeView).AstIdentifierForPreview.Name + ":text";
            Assert.IsTrue(helix.Element3DDictionary.ContainsKey(labelKey), "Label has not been added to selected geometry item");
            var geometry = (helix.Element3DDictionary[labelKey] as GeometryModel3D).Geometry as BillboardText3D;
            Assert.AreEqual(expectedNumberOfLabels, geometry.TextInfo.Count);
        }

        private Watch3DView FindFirstWatch3DNodeView()
        {
            var views = View.ChildrenOfType<Watch3DView>();
            return views.Last();
        }

        [Test, Category("Failure")]
        public void GeometryPreviewWhenClickingArrayItemInPreview()
        {
            OpenVisualizationTest("magn_10809.dyn");
            RunCurrentModel();
            DispatcherUtil.DoEvents();

            var vm = ViewModel.BackgroundPreviewViewModel as HelixWatch3DViewModel;
            Assert.NotNull(vm);

            // select original node
            vm.AddLabelForPath("var_88f09e6c057f4a5c95a7f4f0b25161e2:0:0:0");
            var originalNode = vm.Element3DDictionary["var_88f09e6c057f4a5c95a7f4f0b25161e2:0:0:0" + ":mesh"];
            var otherNode = vm.Element3DDictionary["var_88f09e6c057f4a5c95a7f4f0b25161e2:0:0:1" + ":mesh"];
            Assert.IsTrue(AttachedProperties.GetShowSelected(originalNode));
            Assert.IsFalse(AttachedProperties.GetShowSelected(otherNode));

            // deselect original node
            vm.AddLabelForPath("var_88f09e6c057f4a5c95a7f4f0b25161e2:0:0:0");
            Assert.IsFalse(AttachedProperties.GetShowSelected(originalNode));
            Assert.IsFalse(AttachedProperties.GetShowSelected(otherNode));

            // select another node
            vm.AddLabelForPath("var_88f09e6c057f4a5c95a7f4f0b25161e2:0:0:1");
            Assert.IsFalse(AttachedProperties.GetShowSelected(originalNode));
            Assert.IsTrue(AttachedProperties.GetShowSelected(otherNode));

            // Select node one level up
            vm.AddLabelForPath("var_88f09e6c057f4a5c95a7f4f0b25161e2:0:0");
            Assert.IsTrue(AttachedProperties.GetShowSelected(originalNode));
            Assert.IsTrue(AttachedProperties.GetShowSelected(otherNode));
        }

        [Test]
        public void InstancesAreAddedToBackGroundPreviewForEachMatrix()
        {
            Model.LibraryServices.ImportLibrary("FFITarget.dll");
            OpenVisualizationTest("instancing_pyramids.dyn");
            RunCurrentModel();
            DispatcherUtil.DoEvents();
            //this graph displays a plane and the instances
            Assert.AreEqual(2, BackgroundPreviewGeometry.NumberOfVisibleMeshes());
            //6x6x6 instances
            Assert.AreEqual(6 * 6 * 6, BackgroundPreviewGeometry.TotalMeshInstancesToRender());

        }
        [Test]
        public void InstancedLinesAreAddedToBackGroundPreviewForEachMatrix()
        {
            Model.LibraryServices.ImportLibrary("FFITarget.dll");
            OpenVisualizationTest("instancing_lines.dyn");
            RunCurrentModel();
            DispatcherUtil.DoEvents();
            //this graph displays a grid and the instances
            Assert.AreEqual(2, BackgroundPreviewGeometry.NumberOfVisibleCurves());
            //6x6x6 instances
            Assert.AreEqual(6 * 6 * 6, BackgroundPreviewGeometry.TotalLineInstancesToRender());

        }
        [Test]
        public void InstancedMeshesAndLinesAreAddedToBackGroundPreviewForEachMatrixWhenShowEdgesEnabled()
        {
            Model.LibraryServices.ImportLibrary("FFITarget.dll");
            OpenVisualizationTest("instancing_cubes_cones_edges.dyn");
            RunCurrentModel();
            DispatcherUtil.DoEvents();

            Assert.AreEqual(0, BackgroundPreviewGeometry.NumberOfVisibleCurves());
            ViewModel.RenderPackageFactoryViewModel.ShowEdges = true;
            //this graph displays a grid, cones, cone edges, cube instances, cube edge instances.
            Assert.AreEqual(2, BackgroundPreviewGeometry.NumberOfVisibleCurves());
            //cone and mesh
            Assert.AreEqual(2, BackgroundPreviewGeometry.NumberOfVisibleMeshes());

           // cube instance edges
            Assert.AreEqual(5 * 5 * 5, BackgroundPreviewGeometry.TotalLineInstancesToRender());
            // cube instance meshes
            Assert.AreEqual(5 * 5 * 5, BackgroundPreviewGeometry.TotalMeshInstancesToRender());

        }
        [Test]
        public void InstancedShowEdgesAreCorrect()
        {
            Model.LibraryServices.ImportLibrary("FFITarget.dll");
            OpenVisualizationTest("instancing_cubes_edges.dyn");
            RunCurrentModel();
            DispatcherUtil.DoEvents();
            //assert cube is created not at origin.
            var result = GetPreviewValue("2264fad6b59640d0b753ba81c1f53f43").ToString();
            Assert.AreEqual("Point(X = 2.000, Y = 2.000, Z = 2.000)",result);

            ViewModel.RenderPackageFactoryViewModel.ShowEdges = true;

            // assert that the cube edges have been tessellated back at origin.
            // not at the location of the first cube.
            var edgeVerts = BackgroundPreviewGeometry.Curves().SelectMany(x => x.Geometry.Positions);
            edgeVerts.ToList().ForEach(x => Console.WriteLine(x));

        Assert.AreEqual(@"X:0.5 Y:0.5 Z:0.5
X: 0.5 Y: 0.5 Z: -0.5
X: 0.5 Y: 0.5 Z: -0.5
X: -0.5 Y: 0.5 Z: -0.5
X: -0.5 Y: 0.5 Z: -0.5
X: -0.5 Y: 0.5 Z: 0.5
X: -0.5 Y: 0.5 Z: 0.5
X: 0.5 Y: 0.5 Z: 0.5
X: 0.5 Y: -0.5 Z: -0.5
X: 0.5 Y: -0.5 Z: 0.5
X: 0.5 Y: -0.5 Z: 0.5
X: -0.5 Y: -0.5 Z: 0.5
X: -0.5 Y: -0.5 Z: 0.5
X: -0.5 Y: -0.5 Z: -0.5
X: -0.5 Y: -0.5 Z: -0.5
X: 0.5 Y: -0.5 Z: -0.5
X: -0.5 Y: 0.5 Z: 0.5
X: -0.5 Y: -0.5 Z: 0.5
X: 0.5 Y: 0.5 Z: 0.5
X: 0.5 Y: -0.5 Z: 0.5
X: -0.5 Y: 0.5 Z: -0.5
X: -0.5 Y: -0.5 Z: -0.5
X: 0.5 Y: 0.5 Z: -0.5
X: 0.5 Y: -0.5 Z: -0.5".Replace(" ",string.Empty),
                System.String.Join(Environment.NewLine, edgeVerts.Select(x=>x.ToString())).Replace(" ",string.Empty));
        }

        [Test]
        public void StandardCurvesAndInstancedCurvesAndAreAddedToBackGroundPreviewForWhenTesselatedFromOneNodeExample1()
        {
            ViewModel.RenderPackageFactoryViewModel.UseRenderInstancing = true;

            Model.LibraryServices.ImportLibrary("FFITarget.dll");
            OpenVisualizationTest("MixedListOfInstancedAndStandardCurves.dyn");
            RunCurrentModel();
            DispatcherUtil.DoEvents();

            //this graph displays a 3 lines.
            Assert.AreEqual(3, BackgroundPreviewGeometry.TotalCurvesMinusInstances());

            //this graph displays 2 rectangle instances.
            Assert.AreEqual(2, BackgroundPreviewGeometry.TotalLineInstancesToRender());

            Assert.AreEqual(false, BackgroundPreviewGeometry.AnyLargerIndicesThanVertexCount());

            Assert.AreEqual(false, BackgroundPreviewGeometry.AnyNegativeIndices());
        }

        [Test]
        public void InstanceGeometryWithinCodeBlock()
        {
            ViewModel.RenderPackageFactoryViewModel.UseRenderInstancing = true;

            Model.LibraryServices.ImportLibrary("FFITarget.dll");
            OpenVisualizationTest("InstancingWithinCodeBlock.dyn");
            RunCurrentModel();
            DispatcherUtil.DoEvents();

            //this graph displays 2 rectangle instances.
            Assert.AreEqual(2, BackgroundPreviewGeometry.TotalLineInstancesToRender());
        }

        [Test]
        public void Watch3dNodeDisposal_DoesNotBreakBackGroundPreview()
        {
           OpenVisualizationTest("FirstRunWatch3D.dyn");
           RunCurrentModel();
           DispatcherUtil.DoEvents();
            //asset that background preview contains a mesh.
            Assert.AreEqual(1, BackgroundPreviewGeometry.NumberOfVisibleMeshes());

            //now delete watch3d and the cube constructor node
            var delCommand = new DynamoModel.DeleteModelCommand("60a5fa8a-c0ef-41c8-b717-5465ef759f80");
            var del2Command = new DynamoModel.DeleteModelCommand("fb256aa2-819a-4037-80fb-40dc2a70f2f0");
            Model.ExecuteCommand(delCommand);
            Model.ExecuteCommand(del2Command);
            RunCurrentModel();
            DispatcherUtil.DoEvents();
            Assert.AreEqual(0, BackgroundPreviewGeometry.NumberOfVisibleMeshes());

            //recreate the cube node
            var undocommand = new DynamoModel.UndoRedoCommand(DynamoModel.UndoRedoCommand.Operation.Undo);
            Model.ExecuteCommand(undocommand);
            RunCurrentModel();
            DispatcherUtil.DoEvents();
            Assert.AreEqual(1, BackgroundPreviewGeometry.NumberOfVisibleMeshes());
            Assert.NotNull(HelixWatch3DViewModel.WhiteMaterial);
            Assert.NotNull(HelixWatch3DViewModel.SelectedMaterial);
            Assert.NotNull(HelixWatch3DViewModel.FrozenMaterial);
            Assert.NotNull(HelixWatch3DViewModel.IsolatedMaterial);
        }

    }

    internal static class GeometryDictionaryExtensions
    {
        private static List<string> keyList = new List<string>()
            {
                HelixWatch3DViewModel.DefaultAxesName,
                HelixWatch3DViewModel.DefaultGridName,
                HelixWatch3DViewModel.HeadLightName,
                HelixWatch3DViewModel.DefaultLightName
            };

        public static int TotalPoints(this IEnumerable<Element3D> dictionary)
        {
            var points = dictionary.Where(g => g is PointGeometryModel3D && !keyList.Contains(g.Name)).ToArray();

            return points.Any()
                ? points.SelectMany(g => ((PointGeometryModel3D)g).Geometry.Positions).Count()
                : 0;
        }

        /// <summary>
        /// Returns the total number of DynamoGeometryModel3D objects.
        ///
        /// Each DynamoGeometryModel3D object may contain more than one mesh.
        /// </summary>
        /// <param name="dictionary"></param>
        /// <returns></returns>
        public static int TotalMeshes(this IEnumerable<Element3D> dictionary)
        {
            return dictionary.Count(g => g is DynamoGeometryModel3D && !keyList.Contains(g.Name));
        }

        public static IEnumerable<DynamoGeometryModel3D> Meshes(this IEnumerable<Element3D> geometry)
        {
            var candidates = geometry.Where(g => g is DynamoGeometryModel3D && !keyList.Contains(g.Name));
            return candidates.Cast<DynamoGeometryModel3D>();
        }

        public static IEnumerable<LineGeometryModel3D> Curves(this IEnumerable<Element3D> geometry)
        {
            var candidates = geometry.Where(g => g is LineGeometryModel3D && !keyList.Contains(g.Name));
            return candidates.Cast<LineGeometryModel3D>();
        }

        public static IEnumerable<PointGeometryModel3D> Points(this IEnumerable<Element3D> geometry)
        {
            var candidates = geometry.Where(g => g is PointGeometryModel3D && !keyList.Contains(g.Name));
            return candidates.Cast<PointGeometryModel3D>();
        }

        public static bool IsDead(this GeometryModel3D geometry)
        {
            if (geometry is PointGeometryModel3D || geometry is LineGeometryModel3D)
            {
                return geometry.Geometry.Colors.All(c => c == HelixWatch3DViewModel.DefaultDeadColor);
            }

            if (geometry is DynamoGeometryModel3D)
            {
                return geometry.Geometry.Colors.All(c => c.Alpha < 1.0f);
            }

            return false;
        }

        public static bool IsAlive(this GeometryModel3D geometry)
        {
            if (geometry is PointGeometryModel3D)
            {
                return geometry.Geometry.Colors.All(c => c == HelixWatch3DViewModel.DefaultPointColor);
            }

            if (geometry is LineGeometryModel3D)
            {
                return geometry.Geometry.Colors.All(c => c == HelixWatch3DViewModel.DefaultLineColor);
            }

            if (geometry is DynamoGeometryModel3D)
            {
                return geometry.Geometry.Colors.All(c => c.Alpha == 1.0f);
            }

            return false;
        }

        public static int TotalCurves(this IEnumerable<Element3D> dictionary)
        {
            var lines = dictionary.Where(g => g is LineGeometryModel3D && ! keyList.Contains(g.Name)).ToArray();

            return lines.Any()
                ? lines.SelectMany(g => ((LineGeometryModel3D)g).Geometry.Positions).Count()/2
                : 0;
        }

        public static int TotalCurvesMinusInstances(this IEnumerable<Element3D> dictionary)
        {
            var lines = dictionary.Where(g => g is LineGeometryModel3D && !keyList.Contains(g.Name) && ((LineGeometryModel3D)g).Instances == null).ToArray();

            return lines.Any()
                ? lines.SelectMany(g => ((LineGeometryModel3D)g).Geometry.Positions).Count() / 2
                : 0;
        }

        public static bool AnyNegativeIndices(this IEnumerable<Element3D> dictionary)
        {
            var lines = dictionary.Where(g => g is LineGeometryModel3D && !keyList.Contains(g.Name) && ((LineGeometryModel3D)g).Instances == null).ToArray();

            foreach(var line in lines)
            {
                var indices = ((LineGeometryModel3D)line).Geometry.Indices;
                if (indices.Any(i => i < 0))
                    return true;
            }

            return false;
        }

        public static bool AnyLargerIndicesThanVertexCount(this IEnumerable<Element3D> dictionary)
        {
            var lines = dictionary.Where(g => g is LineGeometryModel3D && !keyList.Contains(g.Name) && ((LineGeometryModel3D)g).Instances == null).ToArray();

            foreach (var line in lines)
            {
                var max = ((LineGeometryModel3D)line).Geometry.Positions.Count();

                var indices = ((LineGeometryModel3D)line).Geometry.Indices;
                if (indices.Any(i => i > max))
                    return true;
            }

            return false;
        }

        public static int TotalText(this IEnumerable<Element3D> dictionary)
        {
            var text = dictionary
                .Where(g => g is BillboardTextModel3D && !keyList.Contains(g.Name))
                .Cast<BillboardTextModel3D>()
                .Select(bb=>bb.Geometry).Cast<BillboardText3D>()
                .ToArray();

            return text.Any()
                ? text.Where(t=>t != null).SelectMany(t=>t.TextInfo).Count()
                : 0;
        }

        public static int TotalCurveVerticesOfColor(this IEnumerable<Element3D> dictionary, Color4 color)
        {
            var geoms = dictionary.Where(g => g is LineGeometryModel3D && !keyList.Contains(g.Name)).Cast<LineGeometryModel3D>();

            return geoms.Sum(g => g.Geometry.Colors.Count(c => c == color));
        }

        public static bool HasNumberOfPointsCurvesAndMeshes(this IEnumerable<Element3D> dictionary, int numberOfPoints,
            int numberOfCurves, int numberOfMeshes)
        {
            return dictionary.TotalPoints() == numberOfPoints &&
                   dictionary.TotalCurves() == numberOfCurves &&
                   dictionary.TotalMeshes() == numberOfMeshes;
        }

        public static int NumberOfInvisiblePoints(this IEnumerable<Element3D> dictionary)
        {
            var points = dictionary.Where(g => g is PointGeometryModel3D && !keyList.Contains(g.Name)).ToArray();

            return points.Any() ? points.Count(g => g.Visibility == Visibility.Hidden) : 0;
        }

        public static int NumberOfVisiblePoints(this IEnumerable<Element3D> dictionary)
        {
            var points = dictionary.Where(g => g is PointGeometryModel3D && !keyList.Contains(g.Name)).ToArray();

            return points.Any() ? points.Count(g => g.Visibility == Visibility.Visible) : 0;
        }

        public static int NumberOfInvisibleCurves(this IEnumerable<Element3D> dictionary)
        {
            var lines = dictionary.Where(g => g is LineGeometryModel3D && !keyList.Contains(g.Name)).ToArray();

            return lines.Any() ? lines.Count(g => g.Visibility == Visibility.Hidden) : 0;
        }

        public static int NumberOfVisibleCurves(this IEnumerable<Element3D> dictionary)
        {
            var lines = dictionary.Where(g => g is LineGeometryModel3D && !keyList.Contains(g.Name)).ToArray();

            return lines.Any() ? lines.Count(g => g.Visibility == Visibility.Visible) : 0;
        }

        public static int NumberOfInvisibleMeshes(this IEnumerable<Element3D> dictionary)
        {
            var geoms = dictionary.Where(g => g is DynamoGeometryModel3D).ToArray();
            return geoms.Any() ? geoms.Count(g => g.Visibility == Visibility.Hidden) : 0;
        }

        public static int NumberOfVisibleMeshes(this IEnumerable<Element3D> dictionary)
        {
            var geoms = dictionary.Where(g => g is DynamoGeometryModel3D).ToArray();
            return geoms.Any() ? geoms.Count(g => g.Visibility == Visibility.Visible) : 0;
        }

        public static bool HasVisibleObjects(this IEnumerable<Element3D> dictionary)
        {
            return dictionary.Any(g => g.Visibility == Visibility.Visible);
        }

        public static bool HasNoUserCreatedModel3DObjects(this IEnumerable<Element3D> dictionary)
        {
            return dictionary.All(g => keyList.Contains(g.Name));
        }

        public static bool HasAnyMeshes(this IEnumerable<Element3D> dictionary)
        {
            return dictionary.TotalMeshes() > 0;
        }

        public static int TotalMeshVerticesToRender(this IEnumerable<Element3D> dictionary)
        {
            var geoms = dictionary.Where(g => g is DynamoGeometryModel3D && !keyList.Contains(g.Name)).Cast<DynamoGeometryModel3D>();

            return geoms.Any()? geoms.SelectMany(g=>g.Geometry.Positions).Count() : 0;
        }
        public static int TotalMeshInstancesToRender(this IEnumerable<Element3D> dictionary)
        {
            var geoms = dictionary.Where(g => g is DynamoGeometryModel3D && !keyList.Contains(g.Name)).Cast<DynamoGeometryModel3D>();

            return geoms.Any() ? geoms.Where(g => g.Instances!=null &&g.Instances.Any()).SelectMany(g=>g.Instances).Count() : 0;
        }
        public static int TotalLineInstancesToRender(this IEnumerable<Element3D> dictionary)
        {
            var geoms = dictionary.Where(g => g is DynamoLineGeometryModel3D && !keyList.Contains(g.Name)).Cast<DynamoLineGeometryModel3D>();

            return geoms.Any() ? geoms.Where(g => g.Instances != null && g.Instances.Any()).SelectMany(g => g.Instances).Count() : 0;
        }

        public static bool HasAnyMeshVerticesOfColor(this IEnumerable<Element3D> dictionary, Color4 color)
        {
            var geoms = dictionary.Where(g => g is DynamoGeometryModel3D && !keyList.Contains(g.Name)).Cast<DynamoGeometryModel3D>();

            return geoms.Any(g => g.Geometry.Colors.Any(c => c == color));
        }

        public static bool HasMeshVerticesAllOfColor(this IEnumerable<Element3D> dictionary, Color4 color)
        {
            var geoms = dictionary.Where(g => g is DynamoGeometryModel3D && !keyList.Contains(g.Name)).Cast<DynamoGeometryModel3D>();

            return geoms.All(g => g.Geometry.Colors.All(c => c == color));
        }

        public static bool HasAnyColorMappedMeshes(this IEnumerable<Element3D> dictionary)
        {
            var geoms = dictionary.Where(g => g is DynamoGeometryModel3D && !keyList.Contains(g.Name)).Cast<DynamoGeometryModel3D>();

            return geoms.Any(g => ((PhongMaterial)g.Material).DiffuseMap != null);
        }

        /// <summary>
        /// Checks if a specific Geometry3d object has an exact number of matching colors within its Vertex Color collection.
        /// </summary>
        /// <param name="geomModel"></param>
        /// <param name="color"></param>
        /// <param name="count"></param>
        /// <returns></returns>
        public static bool HasSpecificColorCount(this GeometryModel3D geomModel, Color4 color, int count)
        {
            var colorsFromObj = geomModel.Geometry.Colors;
            var matchingColorsFromObjCount = colorsFromObj.Where(x => x == color).Count();
            return count == matchingColorsFromObjCount;
        }
    }
}
