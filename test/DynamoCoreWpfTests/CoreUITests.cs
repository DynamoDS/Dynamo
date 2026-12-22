using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Threading;
using CoreNodeModels.Input;
using Dynamo.Configuration;
using Dynamo.Controls;
using Dynamo.Extensions;
using Dynamo.Graph;
using Dynamo.Graph.Annotations;
using Dynamo.Graph.Connectors;
using Dynamo.Graph.Nodes;
using Dynamo.Graph.Nodes.ZeroTouch;
using Dynamo.Graph.Notes;
using Dynamo.Graph.Workspaces;
using Dynamo.Linting.Interfaces;
using Dynamo.Linting.Rules;
using Dynamo.Models;
using Dynamo.Scheduler;
using Dynamo.Selection;
using Dynamo.Services;
using Dynamo.UI.Controls;
using Dynamo.Utilities;
using Dynamo.ViewModels;
using Dynamo.Views;
using Dynamo.Wpf.Utilities;
using DynamoCoreWpfTests.Utility;
using Moq;
using Moq.Protected;
using NUnit.Framework;
using SystemTestServices;
using WpfResources = Dynamo.Wpf.Properties.Resources;
using Thickness = System.Windows.Thickness;

namespace DynamoCoreWpfTests
{
    [TestFixture]
    public class CoreUserInterfaceTests : SystemTestBase
    {
        [TearDown]
        public override void TearDown()
        {
            DynamoSelection.Instance.ClearSelection();
            base.TearDown();
        }

        #region SaveImageCommand

        [Test]
        [Category("DynamoUI")]
        public void CanSaveImage()
        {
            // Save image command now requires the workspace to be not empty.
            var testPath = GetTestDirectory(ExecutingDirectory);
            var openPath = Path.Combine(testPath, @"core\nodeLocationTest.dyn");

            OpenDynamoDefinition(openPath);
            DispatcherUtil.DoEvents(); // Allows visual tree to be reconstructed.

            string path = Path.Combine(TempFolder, "output.png");
            ViewModel.SaveImageCommand.Execute(path);

            Assert.True(File.Exists(path));
            File.Delete(path);
            Assert.False(File.Exists(path));
        }

        [Test]
        [Category("DynamoUI")]
        public void CannotSaveImageWithBadPath()
        {
            // A node is needed so the save gets as far as writing the file.
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(new DoubleInput { X = 0, Y = 0 }, false);
            DispatcherUtil.DoEvents();

            string path = "W;\aelout put.png";

            var args = new ImageSaveEventArgs(path);
            ViewModel.OnRequestSaveImage(ViewModel, args);
            Assert.IsFalse(args.Success, "The save must be marked as failed when the path cannot be written.");
            Assert.AreEqual(WorkspaceView.ExportImageResult.WriteFailed, args.ExportResult);

            ViewModel.SaveImageCommand.Execute(path);

            Assert.False(File.Exists(path));
        }

        #endregion

        #region ToggleConsoleShowingCommand

        [Test]
        [Category("DynamoUI")]
        public void CanHideConsoleWhenShown()
        {
            ViewModel.ToggleConsoleShowingCommand.Execute(null);
            Assert.True(ViewModel.ConsoleHeight > 0);
        }

        [Test]
        [Category("DynamoUI")]
        public void ConsoleIsHiddenOnOpen()
        {
            Assert.False(ViewModel.ConsoleHeight > 0);
        }

        [Test]
        [Category("DynamoUI")]
        public void CanShowConsoleWhenHidden()
        {
            ViewModel.ToggleConsoleShowingCommand.Execute(null);
            Assert.True(ViewModel.ConsoleHeight > 0);

            ViewModel.ToggleConsoleShowingCommand.Execute(null);
            Assert.False(ViewModel.ConsoleHeight > 0);
        }

        #endregion

        #region Zoom In and Out canvas

        [Test]
        [Category("DynamoUI")]
        public void CanZoom()
        {
            WorkspaceModel workspaceModel = ViewModel.CurrentSpaceViewModel.Model;
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;
            double zoom;

            // Test Zoom in
            zoom = workspaceVM.Zoom;
            if ( ViewModel.ZoomInCommand.CanExecute(null) )
                ViewModel.ZoomInCommand.Execute(null);
            Assert.Greater(workspaceVM.Zoom, zoom);

            // Test Zoom out
            zoom = workspaceVM.Zoom;
            if (ViewModel.ZoomOutCommand.CanExecute(null))
                ViewModel.ZoomOutCommand.Execute(null);
            Assert.Greater(zoom, workspaceVM.Zoom);

            // Test can set zoom (at random zoom for 10 times)
            int testLoop = 10;
            for (int i = 0; i < testLoop; i++)
            {
                // Get random number for the zoom
                double upperBound = WorkspaceViewModel.ZOOM_MAXIMUM;
                double lowerBound = WorkspaceViewModel.ZOOM_MINIMUM;
                Random random = new Random();
                double randomNumber = random.NextDouble() * (upperBound - lowerBound) + lowerBound;

                if (ViewModel.CurrentSpaceViewModel.SetZoomCommand.CanExecute(randomNumber))
                    ViewModel.CurrentSpaceViewModel.SetZoomCommand.Execute(randomNumber);

                // Check Zoom is correct
                Assert.AreEqual(randomNumber, workspaceVM.Zoom);
            }

            // Border Test for Set Zoom
            // Min zoom
            zoom = WorkspaceViewModel.ZOOM_MINIMUM;
            if (workspaceVM.SetZoomCommand.CanExecute(zoom))
                workspaceVM.SetZoomCommand.Execute(zoom);
            Assert.AreEqual(zoom, workspaceVM.Zoom);
            // Zoom out over limit (check that it does not zoom out)
            if (ViewModel.ZoomOutCommand.CanExecute(null))
                ViewModel.ZoomOutCommand.Execute(null);
            Assert.AreEqual(zoom, workspaceVM.Zoom);

            // Max zoom
            zoom = WorkspaceViewModel.ZOOM_MAXIMUM;
            if (workspaceVM.SetZoomCommand.CanExecute(zoom))
                workspaceVM.SetZoomCommand.Execute(zoom);
            Assert.AreEqual(zoom, workspaceVM.Zoom);
            // Zoom in over limit (check that it does not zoom in)
            if (ViewModel.ZoomInCommand.CanExecute(null))
                ViewModel.ZoomInCommand.Execute(null);
            Assert.AreEqual(zoom, workspaceVM.Zoom);

            // Above Max Limit Test
            zoom = WorkspaceViewModel.ZOOM_MAXIMUM + 0.1;
            if (workspaceVM.SetZoomCommand.CanExecute(zoom))
                workspaceVM.SetZoomCommand.Execute(zoom);
            Assert.AreNotEqual(zoom, workspaceVM.Zoom);

            // Below Min Limit Test
            zoom = WorkspaceViewModel.ZOOM_MINIMUM - 0.1;
            if (workspaceVM.SetZoomCommand.CanExecute(zoom))
                workspaceVM.SetZoomCommand.Execute(zoom);
            Assert.AreNotEqual(zoom, workspaceVM.Zoom);

            // Stress Test
            // Zoom in and out repeatly
            for (int i = 0; i < 20; i++)
            {
                for (int stepIn = 0; stepIn < 20; stepIn++)
                {
                    if (ViewModel.ZoomInCommand.CanExecute(null))
                        ViewModel.ZoomInCommand.Execute(null);
                }
                for (int stepOut = 0; stepOut < 20; stepOut++)
                {
                    if (ViewModel.ZoomOutCommand.CanExecute(null))
                        ViewModel.ZoomOutCommand.Execute(null);
                }
            }
            // Doesn't crash the system
            Assert.True(true);
        }

        #endregion

        #region Pan Left, Right, Top, Down Canvas

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void CanPanLeft()
        {
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;

            int numOfPanTested = 100;
            double posX = workspaceVM.X;
            double posY = workspaceVM.Y;

            // Pan left repeatly
            for (int i = 0; i < numOfPanTested; i++)
            {
                if (ViewModel.PanCommand.CanExecute("Left"))
                    ViewModel.PanCommand.Execute("Left");
            }

            Assert.Greater(workspaceVM.X, posX);
            Assert.AreEqual(workspaceVM.Y, posY);
        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void CanPanRight()
        {
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;

            int numOfPanTested = 100;
            double posX = workspaceVM.X;
            double posY = workspaceVM.Y;

            // Pan left repeatly
            for (int i = 0; i < numOfPanTested; i++)
            {
                if (ViewModel.PanCommand.CanExecute("Right"))
                    ViewModel.PanCommand.Execute("Right");
            }

            Assert.Greater(posX, workspaceVM.X);
            Assert.AreEqual(workspaceVM.Y, posY);
        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void CanPanUp()
        {
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;

            int numOfPanTested = 100;
            double posX = workspaceVM.X;
            double posY = workspaceVM.Y;

            // Pan left repeatly
            for (int i = 0; i < numOfPanTested; i++)
            {
                if (ViewModel.PanCommand.CanExecute("Up"))
                    ViewModel.PanCommand.Execute("Up");
            }

            Assert.AreEqual(posX, workspaceVM.X);
            Assert.Greater(workspaceVM.Y, posY);
        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void CanPanDown()
        {
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;

            int numOfPanTested = 100;
            double posX = workspaceVM.X;
            double posY = workspaceVM.Y;

            // Pan left repeatly
            for (int i = 0; i < numOfPanTested; i++)
            {
                if (ViewModel.PanCommand.CanExecute("Down"))
                    ViewModel.PanCommand.Execute("Down");
            }

            Assert.AreEqual(posX, workspaceVM.X);
            Assert.Greater(posY, workspaceVM.Y);
        }

        #endregion

        #region Fit to View

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void FitViewWithNoNodes()
        {
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;

            double initZoom = workspaceVM.Zoom;
            double initX = workspaceVM.X;
            double initY = workspaceVM.Y;

            // Zoom to max zoom value
            workspaceVM.FitViewInternal();

            // Check for no changes
            Assert.AreEqual(workspaceVM.Zoom, initZoom);
            Assert.AreEqual(workspaceVM.X, initX);
            Assert.AreEqual(workspaceVM.Y, initY);
        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void CanFitView()
        {
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;

            double initZoom = workspaceVM.Zoom;
            double initX = workspaceVM.X;
            double initY = workspaceVM.Y;

            CreateNodeOnCurrentWorkspace();

            // Zoom to max zoom value
            workspaceVM.FitViewInternal();

            // Check for no changes
            Assert.AreNotEqual(workspaceVM.Zoom, initZoom);
            Assert.AreNotEqual(workspaceVM.X, initX);
            Assert.AreNotEqual(workspaceVM.Y, initY);

            ViewModel.CurrentSpaceViewModel.Model.HasUnsavedChanges = false;
        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void CanFitViewTwiceForActualZoom()
        {
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;

            double initZoom = workspaceVM.Zoom;
            double initX = workspaceVM.X;
            double initY = workspaceVM.Y;

            CreateNodeOnCurrentWorkspace();

            // Zoom to max zoom value
            workspaceVM.FitViewInternal();

            // Check for no changes
            Assert.AreNotEqual(workspaceVM.Zoom, initZoom);
            Assert.AreNotEqual(workspaceVM.X, initX);
            Assert.AreNotEqual(workspaceVM.Y, initY);

            ViewModel.CurrentSpace.HasUnsavedChanges = false;
        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void FitViewStressTest()
        {
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;

            double initZoom = workspaceVM.Zoom;
            double initX = workspaceVM.X;
            double initY = workspaceVM.Y;

            CreateNodeOnCurrentWorkspace();

            for (int i = 0; i < 100; i++)
            {
                // Zoom to max zoom value
                workspaceVM.FitViewInternal();
            }

            // Not crashed
            Assert.True(true);

            ViewModel.CurrentSpace.HasUnsavedChanges = false;
        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void CanFitViewResetByZoom()
        {
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;

            CreateNodeOnCurrentWorkspace();

            workspaceVM.FitViewInternal();

            double curZoom = workspaceVM.Zoom;
            double curX = workspaceVM.X;
            double curY = workspaceVM.Y;

            // Do some zoom action before FitView again
            ViewModel.ZoomIn(null);

            workspaceVM.FitViewInternal();

            // Check actual zoom
            Assert.AreEqual(workspaceVM.Zoom, curZoom);
            Assert.AreEqual(workspaceVM.X, curX);
            Assert.AreEqual(workspaceVM.Y, curY);

            ViewModel.CurrentSpace.HasUnsavedChanges = false;
        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void CanFitViewResetByPan()
        {
            WorkspaceViewModel workspaceVM = ViewModel.CurrentSpaceViewModel;

            CreateNodeOnCurrentWorkspace();

            workspaceVM.FitViewInternal();

            double curZoom = workspaceVM.Zoom;
            double curX = workspaceVM.X;
            double curY = workspaceVM.Y;

            // Do some pan action before FitView again
            ViewModel.Pan("Up" as object);

            workspaceVM.FitViewInternal();

            // Check actual zoom
            Assert.AreEqual(workspaceVM.Zoom, curZoom);
            Assert.AreEqual(workspaceVM.X, curX);
            Assert.AreEqual(workspaceVM.Y, curY);

            ViewModel.CurrentSpace.HasUnsavedChanges = false;
        }

        // Add a number node on workspace
        private void CreateNodeOnCurrentWorkspace()
        {
            // Create number node
            var numNode = new DoubleInput { X = 100, Y = 100 };
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(numNode, true);
        }

        #endregion

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void PreferenceSetting_RenderPrecision()
        {
            // Test that RenderPrecision setting works as expected
            ViewModel.RenderPackageFactoryViewModel.MaxTessellationDivisions = 256;
            Assert.AreEqual(256, ViewModel.Model.PreferenceSettings.RenderPrecision);

            ViewModel.RenderPackageFactoryViewModel.MaxTessellationDivisions = 128;
            Assert.AreEqual(128, ViewModel.Model.PreferenceSettings.RenderPrecision);

            // Test serialization of RenderPrecision
            string tempPath = System.IO.Path.GetTempPath();
            tempPath = Path.Combine(tempPath, "userPreference.xml");

            PreferenceSettings initalSetting = new PreferenceSettings();
            PreferenceSettings resultSetting;

            initalSetting.RenderPrecision = 256;

            initalSetting.Save(tempPath);
            resultSetting = PreferenceSettings.Load(tempPath);

            Assert.AreEqual(resultSetting.RenderPrecision, initalSetting.RenderPrecision);

            // Test loading old settings file without render precision attribute
            var filePath = Path.Combine(GetTestDirectory(ExecutingDirectory), @"settings\DynamoSettings-WithoutRenderPrecision.xml");
            PreferenceSettings WithoutRenderPrecision = PreferenceSettings.Load(filePath);
            Assert.AreEqual(WithoutRenderPrecision.RenderPrecision, 128);
        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void PreferenceSetting_GroupStyles()
        {
            // Test that the group style list is being initialized with a non-empty list
            Assert.NotNull(ViewModel.PreferenceSettings.GroupStyleItemsList);

            //Now by default we will have always 4 GroupStyles added by Dynamo
            Assert.AreEqual(4, ViewModel.PreferenceSettings.GroupStyleItemsList.Count);

            // Test serialization of GroupStyles
            string tempPath = System.IO.Path.GetTempPath();
            tempPath = Path.Combine(tempPath, "userPreference.xml");

            PreferenceSettings initalSetting = new PreferenceSettings();
            PreferenceSettings resultSetting;

            initalSetting.GroupStyleItemsList.Add(new GroupStyleItem {
                HexColorString = "000000",
                Name = "GroupName"
            });

            initalSetting.Save(tempPath);
            resultSetting = PreferenceSettings.Load(tempPath);

            // Test if the customized group styles can be loaded
            Assert.AreEqual(1, initalSetting.GroupStyleItemsList.Count);
            Assert.AreEqual(resultSetting.GroupStyleItemsList[0].Name, initalSetting.GroupStyleItemsList[0].Name);
            Assert.AreEqual(resultSetting.GroupStyleItemsList[0].HexColorString, initalSetting.GroupStyleItemsList[0].HexColorString);

            // Test loading the settings defined in the xml configuration file
            var filePath = Path.Combine(GetTestDirectory(ExecutingDirectory), @"settings\DynamoSettings-OneGroupStyle.xml");
            PreferenceSettings OneGroupStyle = PreferenceSettings.Load(filePath);
            Assert.AreEqual(1, OneGroupStyle.GroupStyleItemsList.Count);
            Assert.AreEqual(OneGroupStyle.GroupStyleItemsList[0].Name, initalSetting.GroupStyleItemsList[0].Name);
            Assert.AreEqual(OneGroupStyle.GroupStyleItemsList[0].HexColorString, initalSetting.GroupStyleItemsList[0].HexColorString);
        }
        

        #region PreferenceSettings
        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void PreferenceSetting()
        {
            // Test Case to ensure that the link for these persistent variable
            // between DynamoViewModel, Model is not broken or replaced.
            #region BackgroundPreviewActive

            var backgroundPreviewName = ViewModel.BackgroundPreviewViewModel.PreferenceWatchName;
            bool expectedValue = !ViewModel.Model.PreferenceSettings.GetIsBackgroundPreviewActive(backgroundPreviewName);
            ViewModel.ToggleFullscreenWatchShowing(null);
            Assert.AreEqual(expectedValue, ViewModel.Model.PreferenceSettings.GetIsBackgroundPreviewActive(backgroundPreviewName));

            expectedValue = !ViewModel.Model.PreferenceSettings.GetIsBackgroundPreviewActive(backgroundPreviewName);
            ViewModel.ToggleFullscreenWatchShowing(null);
            Assert.AreEqual(expectedValue, ViewModel.Model.PreferenceSettings.GetIsBackgroundPreviewActive(backgroundPreviewName));
            #endregion

            #region ConsoleHeight
            int expectedHeight = 100;
            ViewModel.ToggleConsoleShowing(null);
            Assert.AreEqual(expectedHeight, ViewModel.Model.PreferenceSettings.ConsoleHeight);

            expectedHeight = 0;
            ViewModel.ToggleConsoleShowing(null);
            Assert.AreEqual(expectedHeight, ViewModel.Model.PreferenceSettings.ConsoleHeight);
            #endregion

            #region ConnectorType
            ConnectorType expectedConnector = ConnectorType.BEZIER;
            ViewModel.SetConnectorType("BEZIER");
            Assert.AreEqual(expectedConnector, ViewModel.Model.PreferenceSettings.ConnectorType);
            // Now we expect bezier to be created regardless of the preference settings.
            expectedConnector = ConnectorType.BEZIER;
            ViewModel.SetConnectorType("POLYLINE");
            Assert.AreEqual(expectedConnector, ViewModel.Model.PreferenceSettings.ConnectorType);
            #endregion

            #region Collect Information Option
            {
                // Backup the value of Dynamo.IsTestMode and restore it later. The
                // reason for this is 'IsUsageReportingApproved' only returns the
                // actual value when not running in test mode.
                var isTestMode = DynamoModel.IsTestMode;

                // First time run, check if dynamo did set it back to false after running
                Assert.AreEqual(false, UsageReportingManager.Instance.FirstRun);

                RestartTestSetup(startInTestMode: false);

                RestartTestSetup(startInTestMode: false);

                DynamoModel.IsTestMode = isTestMode; // Restore the orignal value.
            }
            #endregion

            #region Save And Load of PreferenceSettings
            // Test if variable can be serialize and deserialize without any issue
            string tempPath = System.IO.Path.GetTempPath();
            tempPath = Path.Combine(tempPath, "userPreference.xml");

            // Force inital state
            PreferenceSettings initalSetting = new PreferenceSettings();
            PreferenceSettings resultSetting;

            #region First Test

            initalSetting.ConnectorType = ConnectorType.BEZIER;
            initalSetting.ConsoleHeight = 100;
            initalSetting.SetIsBackgroundPreviewActive(backgroundPreviewName, true);

            initalSetting.Save(tempPath);
            resultSetting = PreferenceSettings.Load(tempPath);

            Assert.AreEqual(resultSetting.GetIsBackgroundPreviewActive(backgroundPreviewName),
                initalSetting.GetIsBackgroundPreviewActive(backgroundPreviewName));
            Assert.AreEqual(resultSetting.ConnectorType, initalSetting.ConnectorType);
            Assert.AreEqual(resultSetting.ConsoleHeight, initalSetting.ConsoleHeight);
            #endregion

            #region Second Test
            initalSetting.ConnectorType = ConnectorType.POLYLINE;
            initalSetting.ConsoleHeight = 0;
            initalSetting.SetIsBackgroundPreviewActive(backgroundPreviewName, false);

            initalSetting.Save(tempPath);
            resultSetting = PreferenceSettings.Load(tempPath);

            Assert.AreEqual(resultSetting.GetIsBackgroundPreviewActive(backgroundPreviewName),
                initalSetting.GetIsBackgroundPreviewActive(backgroundPreviewName));
            Assert.AreEqual(resultSetting.ConnectorType, initalSetting.ConnectorType);
            Assert.AreEqual(resultSetting.ConsoleHeight, initalSetting.ConsoleHeight);

            // Now we expect bezier to be created regardless of the preference settings.
            Assert.AreEqual(Model.ConnectorType, ConnectorType.BEZIER);
            #endregion

            #endregion

            View.Close();
        }

        [Test]
        public void PreferenceSettings_ShowEdges_DefaultFalse()
        {
            var settings = new PreferenceSettings();
            Assert.False(settings.ShowEdges);
        }

        [Test]
        public void PreferenceSettings_ShowEdges_Toggle()
        {
            ViewModel.RenderPackageFactoryViewModel.ShowEdges = false;
            Assert.False(Model.PreferenceSettings.ShowEdges);

            ViewModel.RenderPackageFactoryViewModel.ShowEdges = true;
            Assert.True(Model.PreferenceSettings.ShowEdges);
        }

        [Test]
        public void PreferenceSettings_ShowEdges_Save()
        {
            // Test if variable can be serialize and deserialize without any issue
            string tempPath = System.IO.Path.GetTempPath();
            tempPath = Path.Combine(tempPath, "userPreference.xml");

            var initalSetting = new PreferenceSettings();
            PreferenceSettings resultSetting;

            initalSetting.ShowEdges = true;
            initalSetting.Save(tempPath);
            resultSetting = PreferenceSettings.Load(tempPath);
            Assert.True(resultSetting.ShowEdges);
        }

        [Test]
        public void PreferenceSettings_IsFirstRun_And_HideReportOptions()
        {
            ViewModel.HideReportOptions = true;
            ViewModel.Model.PreferenceSettings.IsFirstRun = true;
            //force the dynamoview's loaded handler to be called again -
            View.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

            Assert.IsFalse(ViewModel.PreferenceSettings.IsFirstRun);
        }

        [Test]
        public void PreferenceSettingsConnectorTypeRevertsToBezier()
        {
            // Arrange
            var preferences = new PreferenceSettings()
            {
                ConnectorType = ConnectorType.POLYLINE
            };

            var config = new DynamoModel.DefaultStartConfiguration()
            {
                PathResolver = pathResolver,
                StartInTestMode = true,
                ProcessMode = TaskProcessMode.Synchronous,
                Preferences = preferences,
            };

            // Act
            RestartTestSetupWithNewSettings(config, true);

            // Assert
            // Check that prefferenceSettings are set to ConnectorType.POLYLINE
            // but the Models connector type is BEZIER
            Assert.That(Model.PreferenceSettings.ConnectorType == ConnectorType.POLYLINE);
            Assert.That(Model.ConnectorType == ConnectorType.BEZIER);
        }

        /// <summary>
        /// Checks that we are serializing and deserializing the PreferenceSettings.DefaultScaleFactor in DynamoSettings.xml correctly
        /// </summary>
        [Test]
        public void TestImportDefaultScaleFactor()
        {
            string newSettingslFilePath = Path.Combine(TempFolder, "DynamoSettings-NewSettings.xml");

            var defaultSettings = new PreferenceSettings();
            defaultSettings.DefaultScaleFactor = GeometryScalingOptions.ConvertUIToScaleFactor((int)GeometryScaleSize.ExtraLarge);

            //Save in the DynamoSettings.xml the DefaultScaleFactor = 4
            defaultSettings.Save(newSettingslFilePath);

            //Reload the saved settings file
            var updatedSettings = PreferenceSettings.Load(newSettingslFilePath);
            int UIIndex = GeometryScalingOptions.ConvertScaleFactorToUI((int)updatedSettings.DefaultScaleFactor);

            //Validates that the content of DefaultScaleFactor match with ExtraLarge (4)
            Assert.IsTrue(UIIndex == (int)GeometryScaleSize.ExtraLarge);
        }

        private void RestartTestSetup(bool startInTestMode)
        {
            // Shutdown Dynamo and restart it
            View.Close();
            View = null;

            if (ViewModel != null)
            {
                var shutdownParams = new DynamoViewModel.ShutdownParams(
                    shutdownHost: false, allowCancellation: false);

                ViewModel.PerformShutdownSequence(shutdownParams);
                ViewModel = null;
            }

            // Setup Temp PreferenceSetting Location for testing
            PreferenceSettings.DynamoTestPath = Path.Combine(TempFolder, "UserPreferenceTest.xml");

            Model = DynamoModel.Start(
                new DynamoModel.DefaultStartConfiguration()
                {
                    StartInTestMode = startInTestMode,
                    ProcessMode = startInTestMode 
                        ? TaskProcessMode.Synchronous 
                        : TaskProcessMode.Asynchronous,
                    Preferences= PreferenceSettings.Instance
                });

            ViewModel = DynamoViewModel.Start(
                new DynamoViewModel.StartConfiguration()
                {
                    DynamoModel = Model
                });

            var expectedState = startInTestMode
                ? DynamoModel.DynamoModelState.StartedUIless
                : DynamoModel.DynamoModelState.StartedUI;
            Assert.AreEqual(ViewModel.Model.State, expectedState);

            //create the view
            View = new DynamoView(ViewModel);
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        }

        private void RestartTestSetupWithNewSettings(Dynamo.Models.DynamoModel.IStartConfiguration configuration, bool startInTestMode)
        {
            // Shutdown Dynamo and restart it
            View.Close();
            View = null;

            if (ViewModel != null)
            {
                var shutdownParams = new DynamoViewModel.ShutdownParams(
                    shutdownHost: false, allowCancellation: false);

                ViewModel.PerformShutdownSequence(shutdownParams);
                ViewModel = null;
            }

            Model = DynamoModel.Start(configuration);

            ViewModel = DynamoViewModel.Start(
                new DynamoViewModel.StartConfiguration()
                {
                    DynamoModel = Model
                });

            var expectedState = startInTestMode
                ? DynamoModel.DynamoModelState.StartedUIless
                : DynamoModel.DynamoModelState.StartedUI;
            Assert.AreEqual(ViewModel.Model.State, expectedState);

            //create the view
            View = new DynamoView(ViewModel);
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        }

        #endregion

        #region InfoBubble

        [Test]
        [Category("DynamoUI")]
        public void UpdateInfoBubble_ErrorBubble()
        {
            InfoBubbleViewModel infoBubble = new InfoBubbleViewModel(this.ViewModel);
            string content = "This is the test infoBubble";
            InfoBubbleDataPacket inputData_ErrorBubble = new InfoBubbleDataPacket(InfoBubbleViewModel.Style.Error,
                new Point(0, 0), new Point(0, 0), content, InfoBubbleViewModel.Direction.Bottom);

            if (infoBubble.UpdateContentCommand.CanExecute(null))
            {
                infoBubble.UpdateContentCommand.Execute(inputData_ErrorBubble);
                Assert.AreEqual(content, infoBubble.Content);
                Assert.AreEqual(InfoBubbleViewModel.Style.Error, infoBubble.InfoBubbleStyle);
                Assert.AreEqual(InfoBubbleViewModel.Direction.Bottom, infoBubble.ConnectingDirection);
                Assert.IsNull(infoBubble.DocumentationLink);
            }
        }

        [Test, Ignore("Test is no longer feasible.")]
        // Opacity is no longer affecting the visibility of infobubble. This requires opacity of UIElement
        // This test is no longer feasible. Keeping it for future reference
        [Category("DynamoUI")]
        public void Collapse()
        {
            InfoBubbleViewModel infoBubble = new InfoBubbleViewModel(this.ViewModel);
            infoBubble.OnRequestAction(new InfoBubbleEventArgs(InfoBubbleEventArgs.Request.Hide));
            //Assert.AreEqual(0, infoBubble.Opacity);
        }

        #endregion

        #region Notes

        [Test]
        [Category("DynamoUI")]
        public void CanCreateANote()
        {
            ViewModel.AddNoteCommand.Execute(null);
            var note = Model.CurrentWorkspace.Notes.FirstOrDefault();
            Assert.IsNotNull(note);

            //verify the note was created
            Assert.AreEqual(1, Model.CurrentWorkspace.Notes.Count());

            ViewModel.CurrentSpaceViewModel.Model.HasUnsavedChanges = false;
        }

        [Test]
        [Category("DynamoUI")]
        public void CanDeleteANote()
        {
            ViewModel.AddNoteCommand.Execute(null);
            var note = Model.CurrentWorkspace.Notes.FirstOrDefault();
            Assert.IsNotNull(note);

            //verify the note was created
            Assert.AreEqual(1, Model.CurrentWorkspace.Notes.Count());

            //select the note for deletion
            DynamoSelection.Instance.Selection.Add(note);
            Assert.AreEqual(1, DynamoSelection.Instance.Selection.Count);

            //delete the note
            ViewModel.DeleteCommand.Execute(null);
            Assert.AreEqual(0,Model.CurrentWorkspace.Notes.Count());

            ViewModel.CurrentSpaceViewModel.Model.HasUnsavedChanges = false;

        }


        #endregion

        #region Home and End

        private DoubleInput AddHomeEndNode(double x, double y)
        {
            var node = new DoubleInput { X = x, Y = y };
            Model.CurrentWorkspace.AddAndRegisterNode(node, false);
            return node;
        }

        private NoteModel AddHomeEndNote(double x, double y, double width = 80)
        {
            var note = Model.CurrentWorkspace.AddNote(false, x, y, "note", Guid.NewGuid());
            note.Width = width;
            return note;
        }

        private AnnotationModel GroupModels(params ModelBase[] models)
        {
            DynamoSelection.Instance.ClearSelection();
            foreach (var m in models)
            {
                DynamoSelection.Instance.Selection.Add(m);
            }
            ViewModel.AddAnnotationCommand.Execute(null);
            var annotation = Model.CurrentWorkspace.Annotations.Last();
            DynamoSelection.Instance.ClearSelection();
            return annotation;
        }

        private List<ISelectable> RecordSelectionDuring(Action action)
        {
            var added = new List<ISelectable>();
            NotifyCollectionChangedEventHandler handler = (_, e) =>
            {
                if (e.NewItems == null) return;
                foreach (ISelectable item in e.NewItems)
                {
                    added.Add(item);
                }
            };
            DynamoSelection.Instance.Selection.CollectionChanged += handler;
            try
            {
                action();
            }
            finally
            {
                DynamoSelection.Instance.Selection.CollectionChanged -= handler;
            }
            return added;
        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenWorkspaceIsEmptyThenGoToLeftMostNodeIsNoOp()
        {
            var workspaceVM = ViewModel.CurrentSpaceViewModel;
            var initZoom = workspaceVM.Zoom;
            var initX = workspaceVM.X;
            var initY = workspaceVM.Y;

            Assert.DoesNotThrow(() => ViewModel.GoToLeftMostNodeCommand.Execute(null));

            Assert.AreEqual(initZoom, workspaceVM.Zoom);
            Assert.AreEqual(initX, workspaceVM.X);
            Assert.AreEqual(initY, workspaceVM.Y);
            Assert.IsEmpty(DynamoSelection.Instance.Selection);

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenWorkspaceIsEmptyThenGoToRightMostNodeIsNoOp()
        {
            var workspaceVM = ViewModel.CurrentSpaceViewModel;
            var initZoom = workspaceVM.Zoom;
            var initX = workspaceVM.X;
            var initY = workspaceVM.Y;

            Assert.DoesNotThrow(() => ViewModel.GoToRightMostNodeCommand.Execute(null));

            Assert.AreEqual(initZoom, workspaceVM.Zoom);
            Assert.AreEqual(initX, workspaceVM.X);
            Assert.AreEqual(initY, workspaceVM.Y);
            Assert.IsEmpty(DynamoSelection.Instance.Selection);

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenOnlyNodesPresentThenGoToLeftMostNodeSelectsLeftmost()
        {
            var leftNode = AddHomeEndNode(100, 100);
            var rightNode = AddHomeEndNode(500, 100);

            var added = RecordSelectionDuring(
                () => ViewModel.GoToLeftMostNodeCommand.Execute(null));

            CollectionAssert.Contains(added, leftNode);
            CollectionAssert.DoesNotContain(added, rightNode);
            Assert.IsEmpty(DynamoSelection.Instance.Selection);

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenOnlyNodesPresentThenGoToRightMostNodeSelectsRightmost()
        {
            var leftNode = AddHomeEndNode(100, 100);
            var rightNode = AddHomeEndNode(500, 100);

            var added = RecordSelectionDuring(
                () => ViewModel.GoToRightMostNodeCommand.Execute(null));

            CollectionAssert.Contains(added, rightNode);
            CollectionAssert.DoesNotContain(added, leftNode);
            Assert.IsEmpty(DynamoSelection.Instance.Selection);

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenOrphanedNoteIsLeftOfNodesThenGoToLeftMostNodeTargetsTheNote()
        {
            var node = AddHomeEndNode(500, 100);
            var orphanNote = AddHomeEndNote(50, 100);

            var added = RecordSelectionDuring(
                () => ViewModel.GoToLeftMostNodeCommand.Execute(null));

            CollectionAssert.Contains(added, orphanNote);
            CollectionAssert.DoesNotContain(added, node);

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenOrphanedNoteIsRightOfNodesThenGoToRightMostNodeTargetsTheNote()
        {
            var node = AddHomeEndNode(50, 100);
            var orphanNote = AddHomeEndNote(1000, 100);

            var added = RecordSelectionDuring(
                () => ViewModel.GoToRightMostNodeCommand.Execute(null));

            CollectionAssert.Contains(added, orphanNote);
            CollectionAssert.DoesNotContain(added, node);

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenNoteIsInsideNodeGroupAndFurtherLeftThenGoToLeftMostNodeTargetsTheNode()
        {
            // The note inside a node-containing group should ride along via the
            // node candidate; its own (smaller) X must not influence the ranking.
            var node = AddHomeEndNode(500, 100);
            var noteInsideGroup = AddHomeEndNote(50, 100);
            var group = GroupModels(node, noteInsideGroup);

            var added = RecordSelectionDuring(
                () => ViewModel.GoToLeftMostNodeCommand.Execute(null));

            CollectionAssert.Contains(added, node);
            CollectionAssert.Contains(added, group);
            CollectionAssert.DoesNotContain(added, noteInsideGroup);

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenNotesOnlyGroupIsLeftmostThenGoToLeftMostNodeTargetsTheGroup()
        {
            var node = AddHomeEndNode(800, 100);
            var noteA = AddHomeEndNote(50, 100);
            var noteB = AddHomeEndNote(120, 200);
            var notesOnlyGroup = GroupModels(noteA, noteB);

            var added = RecordSelectionDuring(
                () => ViewModel.GoToLeftMostNodeCommand.Execute(null));

            CollectionAssert.Contains(added, notesOnlyGroup);
            CollectionAssert.DoesNotContain(added, node);

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenNotesOnlyGroupIsRightmostThenGoToRightMostNodeTargetsTheGroup()
        {
            var node = AddHomeEndNode(50, 100);
            var noteA = AddHomeEndNote(800, 100);
            var noteB = AddHomeEndNote(900, 200);
            var notesOnlyGroup = GroupModels(noteA, noteB);

            var added = RecordSelectionDuring(
                () => ViewModel.GoToRightMostNodeCommand.Execute(null));

            CollectionAssert.Contains(added, notesOnlyGroup);
            CollectionAssert.DoesNotContain(added, node);

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenWorkspaceHasOnlyOrphanedNotesThenGoToLeftMostNodeStillWorks()
        {
            var leftNote = AddHomeEndNote(50, 100);
            var rightNote = AddHomeEndNote(800, 100);

            var leftAdded = RecordSelectionDuring(
                () => ViewModel.GoToLeftMostNodeCommand.Execute(null));
            CollectionAssert.Contains(leftAdded, leftNote);
            CollectionAssert.DoesNotContain(leftAdded, rightNote);

            var rightAdded = RecordSelectionDuring(
                () => ViewModel.GoToRightMostNodeCommand.Execute(null));
            CollectionAssert.Contains(rightAdded, rightNote);
            CollectionAssert.DoesNotContain(rightAdded, leftNote);

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenSelectionContainsNodeThenHomeAndEndAreDisabled()
        {
            var node = AddHomeEndNode(100, 100);
            DynamoSelection.Instance.Selection.Add(node);

            Assert.IsFalse(ViewModel.GoToLeftMostNodeCommand.CanExecute(null));
            Assert.IsFalse(ViewModel.GoToRightMostNodeCommand.CanExecute(null));

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenSelectionContainsNoteThenHomeAndEndAreDisabled()
        {
            var note = AddHomeEndNote(100, 100);
            DynamoSelection.Instance.Selection.Add(note);

            Assert.IsFalse(ViewModel.GoToLeftMostNodeCommand.CanExecute(null));
            Assert.IsFalse(ViewModel.GoToRightMostNodeCommand.CanExecute(null));

        }

        [Test, Apartment(ApartmentState.STA)]
        [Category("DynamoUI")]
        public void WhenSelectionContainsAnnotationThenHomeAndEndAreDisabled()
        {
            var node = AddHomeEndNode(100, 100);
            var group = GroupModels(node);
            DynamoSelection.Instance.Selection.Add(group);

            Assert.IsFalse(ViewModel.GoToLeftMostNodeCommand.CanExecute(null));
            Assert.IsFalse(ViewModel.GoToRightMostNodeCommand.CanExecute(null));

        }

        #endregion

        [Test]
        [Category("UnitTests")]
        public void TestDraggedNode()
        {
            var addNode = new DSFunction(ViewModel.Model.LibraryServices.GetFunctionDescriptor("+")) { X = 16, Y = 32 };
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(addNode, false);
            NodeModel locatable = ViewModel.Model.CurrentWorkspace.Nodes.First();

            var startPoint = new Point2D(8, 64);
            var dn = new WorkspaceViewModel.DraggedNode(locatable, startPoint);

            // Initial node position.
            Assert.AreEqual(16, locatable.X);
            Assert.AreEqual(32, locatable.Y);

            // Move the mouse cursor to move node.
            dn.Update(new Point2D(-16, 72));
            Assert.AreEqual(-8, locatable.X);
            Assert.AreEqual(40, locatable.Y);
        }

        [Test]
        [Category("UnitTests")]
        public void WorkspaceContextMenu_TestIfOpenOnRightClick()
        {
            var currentWs = View.ChildOfType<WorkspaceView>();
            Assert.IsNotNull(currentWs, "DynamoView does not have any WorkspaceView");
            RightClick(currentWs.zoomBorder);
            DispatcherUtil.DoEvents();
            Assert.IsTrue(currentWs.ContextMenuPopup.IsOpen);
        }

        [Test]
        [Category("UnitTests")]
        public void WorkspaceContextMenu_TestIfNotOpenOnNodeRightClick()
        {
            var currentWs = View.ChildOfType<WorkspaceView>();
            Assert.IsNotNull(currentWs, "DynamoView does not have any WorkspaceView");
            CreateNodeOnCurrentWorkspace();

            DispatcherUtil.DoEvents();
            var node = currentWs.ChildOfType<NodeView>();
            RightClick(node);
            DispatcherUtil.DoEvents();
            // workspace context menu shouldn't be open
            Assert.IsFalse(currentWs.ContextMenuPopup.IsOpen);
        }

        [Test]
        [Category("UnitTests")]
        public void InCanvasSearchTextChangeTriggersOneSearchCommand()
        {
            var currentWs = View.ChildOfType<WorkspaceView>();

            // open context menu
            RightClick(currentWs.zoomBorder);

            // show in-canvas search
            ViewModel.CurrentSpaceViewModel.ShowInCanvasSearchCommand.Execute(ShowHideFlags.Show);

            var searchControl = currentWs.ChildrenOfType<Popup>().Select(x => (x as Popup)?.Child as InCanvasSearchControl).Where(c => c != null).FirstOrDefault();
            Assert.IsNotNull(searchControl);

            DispatcherUtil.DoEvents();

            int count = 0;
            (searchControl.DataContext as SearchViewModel).SearchCommand = new Dynamo.UI.Commands.DelegateCommand((object _) => { count++; });
            searchControl.SearchTextBox.Text = "dsfdf";
            DispatcherUtil.DoEventsLoop(() => count == 1);

            Assert.IsTrue(currentWs.InCanvasSearchBar.IsOpen);
            Assert.AreEqual(count, 1);
        }

        [Test]
        [Category("UnitTests")]
        public void InCanvasSearchTextChangeTriggersOneSearchCommandWithDebounce()
        {
            var currentWs = View.ChildOfType<WorkspaceView>();

            // open context menu
            RightClick(currentWs.zoomBorder);

            // show in-canvas search
            ViewModel.CurrentSpaceViewModel.ShowInCanvasSearchCommand.Execute(ShowHideFlags.Show);

            var searchControl = currentWs.ChildrenOfType<Popup>().Select(x => (x as Popup)?.Child as InCanvasSearchControl).Where(c => c != null).FirstOrDefault();
            Assert.IsNotNull(searchControl);

            DispatcherUtil.DoEvents();

            int count = 0;
            var vm = searchControl.DataContext as SearchViewModel;
            Assert.IsNotNull(vm);
            vm.SearchCommand = new Dynamo.UI.Commands.DelegateCommand((object _) => { count++; });

            // run without debouncer
            vm.searchDebouncer.Dispose();
            vm.searchDebouncer = null; // disable the debouncer
            searchControl.SearchTextBox.Text = "dsfdf";
            DispatcherUtil.DoEventsLoop(() => count == 1);

            Assert.IsTrue(currentWs.InCanvasSearchBar.IsOpen);
            Assert.AreEqual(1, count, "changing the text once should cause a single update");

            int currThreadId = Environment.CurrentManagedThreadId;
            int debouncerThreadId = -1;
            var debouncer = new ActionDebouncer(null);

            int dbCount = 0;
            debouncer.Debounce(100, () =>
            {
                dbCount++;
                debouncerThreadId = Environment.CurrentManagedThreadId;
            });

            DispatcherUtil.DoEventsLoop(() => debouncerThreadId != -1);
            Assert.AreEqual(currThreadId, debouncerThreadId);

            vm.searchDebouncer = debouncer;
            searchControl.SearchTextBox.Text = "dsfdf";
            DispatcherUtil.DoEventsLoop(() => dbCount == 1);
            Assert.AreEqual(1, dbCount);

            // Empty strings should not hit the debounce action
            searchControl.SearchTextBox.Text = "";
            Assert.AreEqual(1, dbCount);
            DispatcherUtil.DoEventsLoop(() => count == 2);
        }

        [Test]
        [Category("UnitTests")]
        public void InCanvasSearchTextWithDebouncer()
        {
            var currentWs = View.ChildOfType<WorkspaceView>();

            // open context menu
            RightClick(currentWs.zoomBorder);

            // show in-canvas search
            ViewModel.CurrentSpaceViewModel.ShowInCanvasSearchCommand.Execute(ShowHideFlags.Show);

            var searchControl = currentWs.ChildrenOfType<Popup>().Select(x => (x as Popup)?.Child as InCanvasSearchControl).Where(c => c != null).FirstOrDefault();
            Assert.IsNotNull(searchControl);

            DispatcherUtil.DoEvents();

            int count = 0;
            var vm = searchControl.DataContext as SearchViewModel;
            Assert.IsNotNull(vm);

            // Check that the default debouncer is setup.
            Assert.IsNotNull(vm.searchDebouncer);

            void Vm_SearchTextChanged(object sender, EventArgs e)
            {
                count++;
                throw new Exception("Failure that should be logged");
            }

            vm.searchDelayTimeout = 50;
            vm.SearchTextChanged += Vm_SearchTextChanged;

            vm.SearchText = "point";
            DispatcherUtil.DoEventsLoop(() => count == 1);
            Assert.AreEqual(1, count, "Search updates were sent out");


            vm.SearchText = "point.by";
            DispatcherUtil.DoEventsLoop(() => count == 2);
            Assert.AreEqual(2, count, "thread sees updated count");

            vm.SearchText = "abcde";
            DispatcherUtil.DoEventsLoop(() => count == 3);
            Assert.AreEqual(3, count, "thread sees updated count");

            searchControl.SearchTextBox.Text = "";
            DispatcherUtil.DoEventsLoop(() => currentWs.InCanvasSearchBar.IsOpen);

            Assert.IsTrue(currentWs.InCanvasSearchBar.IsOpen);
            Assert.AreEqual(4, count, "main sees updated count");
        }

        [Test]
        [Category("UnitTests")]
        public void InCanvasSearchTextChangeTriggersDebouncer()
        {
            var currentWs = View.ChildOfType<WorkspaceView>();

            // open context menu
            RightClick(currentWs.zoomBorder);

            // show in-canvas search
            ViewModel.CurrentSpaceViewModel.ShowInCanvasSearchCommand.Execute(ShowHideFlags.Show);

            var searchControl = currentWs.ChildrenOfType<Popup>().Select(x => (x as Popup)?.Child as InCanvasSearchControl).Where(c => c != null).FirstOrDefault();
            Assert.IsNotNull(searchControl);

            DispatcherUtil.DoEvents();

            int count = 0;
            var vm = searchControl.DataContext as SearchViewModel;
            Assert.IsNotNull(vm);
            vm.SearchCommand = new Dynamo.UI.Commands.DelegateCommand((object _) => { count++; });

            // prepare debounce tests
            vm.searchDelayTimeout = 50;
            var sleepTime = vm.searchDelayTimeout * 2;
            Assert.NotNull(vm.searchDebouncer);

            // run with debouncer
            count = 0;
            searchControl.SearchTextBox.Text = "dsfdfdsfdf";
            Thread.Sleep(sleepTime);
            DispatcherUtil.DoEventsLoop(() => count == 1);

            Assert.IsTrue(currentWs.InCanvasSearchBar.IsOpen);
            Assert.AreEqual(1, count, "changing the text once should cause a single update after timeout expires");

            // multiple updates with debouncer
            count = 0;
            searchControl.SearchTextBox.Text = "dsfdf";
            searchControl.SearchTextBox.Text = "dsfdfdsfdf";
            searchControl.SearchTextBox.Text = "wer";
            searchControl.SearchTextBox.Text = "dsfdf";
            DispatcherUtil.DoEventsLoop(() => count == 1);
            // Do another events loop to make sure no other debouncer actions are triggered
            DispatcherUtil.DoEventsLoop(null, 10);
            Assert.IsTrue(currentWs.InCanvasSearchBar.IsOpen);
            Assert.AreEqual(1, count, "changing the text multiple times in quick succession should cause a single update once timeout expires");

            // multiple updates with empty string debouncer
            count = 0;
            searchControl.SearchTextBox.Text = "dsfdf";
            searchControl.SearchTextBox.Text = "";
            searchControl.SearchTextBox.Text = "dsfdf";
            DispatcherUtil.DoEventsLoop(() => count == 2);
            Assert.IsTrue(currentWs.InCanvasSearchBar.IsOpen);
            Assert.AreEqual(2, count, "changing the text to empty should not trigger the debouncer");

            // test timeout expiration
            count = 0;
            searchControl.SearchTextBox.Text = "dsfdfdsfdf";
            DispatcherUtil.DoEventsLoop(() => count == 1);
            searchControl.SearchTextBox.Text = "dsfdf";
            DispatcherUtil.DoEventsLoop(() => count == 2);

            Assert.IsTrue(currentWs.InCanvasSearchBar.IsOpen);
            Assert.AreEqual(2, count, "2 timeout expirations should cause 2 updates");

            // run with debouncer, then without
            count = 0;
            searchControl.SearchTextBox.Text = "dsfdfdsfdf";
            vm.searchDebouncer.Dispose();
            vm.searchDebouncer = null; // disable debounce
            searchControl.SearchTextBox.Text = "dsfdf";
       
            DispatcherUtil.DoEventsLoop(() => count == 1);
            DispatcherUtil.DoEventsLoop(null, 10);

            Assert.IsTrue(currentWs.InCanvasSearchBar.IsOpen);
            Assert.AreEqual(1, count, "the debounced update should have been cancelled by the immediate set");
        }

        [Test]
        public void WarningShowsWhenSavingWithLinterWarningsOrErrors()
        {
            // Arrange
            var expectedWindowTitle = WpfResources.GraphIssuesOnSave_Title;
            var recivedEvents = new List<string>();
            var savewarnHandler = new Action<SaveWarningOnUnresolvedIssuesArgs>((e) => { recivedEvents.Add(e.TaskDialog.Title); e.TaskDialog.Close(); });
            ViewModel.SaveWarningOnUnresolvedIssuesShows += savewarnHandler;


            Mock<LinterExtensionBase> mockLinter = new Mock<LinterExtensionBase>() { CallBase = true };
            SetupMockLinter(mockLinter);

            var startupParams = new StartupParams(Model);

            mockLinter.Object.InitializeBase(Model.LinterManager);
            mockLinter.Object.Startup(startupParams);
            Model.ExtensionManager.Add(mockLinter.Object);

            OpenDynamoDefinition(Path.Combine(GetTestDirectory(ExecutingDirectory), @"UI/SaveWithIssuesWarning.dyn"));

            var failureNode = new DummyNode();
            Model.ExecuteCommand(new DynamoModel.CreateNodeCommand(failureNode, 0, 0, false, false));

            Model.LinterManager.SetActiveLinter(Model.LinterManager.AvailableLinters
                .Where(x => x.Id == mockLinter.Object.UniqueId)
                .FirstOrDefault());

            // Act
            failureNode.Name = "NewNodeName";
            Assert.That(Model.LinterManager.RuleEvaluationResults.Count > 0);

            ViewModel.ShowSaveDialogIfNeededAndSaveResult(null);

            // Assert
            Assert.That(recivedEvents.Count == 1);
            Assert.That(recivedEvents.First() == expectedWindowTitle);
            ViewModel.SaveWarningOnUnresolvedIssuesShows -= savewarnHandler;

        }

        private void SetupMockLinter(Mock<LinterExtensionBase> mockLinter)
        {
            const string MOCK_LINTER_GUID = "358321af-2633-4697-b475-81632582eba0";
            const string MOCK_LINTER_NAME = "MockLinter";
            const string MOCK_RULE_ID = "1";

            Mock<NodeLinterRule> mockRule = new Mock<NodeLinterRule> { CallBase = true };

            // Setup mock rule
            mockRule.Setup(r => r.Id).Returns(MOCK_RULE_ID);

            // Setup mock LinterExtension
            mockLinter.Setup(e => e.UniqueId).Returns(MOCK_LINTER_GUID);
            mockLinter.Setup(e => e.Name).Returns(MOCK_LINTER_NAME);

            mockRule.Setup(x => x.EvaluationTriggerEvents).
                Returns(new List<string> { nameof(NodeModel.Name) });

            mockRule.Protected().Setup<RuleEvaluationStatusEnum>("EvaluateFunction", ItExpr.IsAny<NodeModel>(), ItExpr.IsAny<string>()).
                Returns((NodeModel node, string changedEvent) => NodeRuleEvaluateFunction(node, changedEvent));

            mockRule.Protected().Setup<List<Tuple<RuleEvaluationStatusEnum, string>>>("InitFunction", ItExpr.IsAny<WorkspaceModel>()).
                Returns((WorkspaceModel wm) => NodeRuleInitFuction(wm));

            mockLinter.Object.AddLinterRule(mockRule.Object);

        }

        private RuleEvaluationStatusEnum NodeRuleEvaluateFunction(NodeModel node, string changedEvent)
        {
            return node.Name == "NewNodeName" ?
                RuleEvaluationStatusEnum.Failed :
                RuleEvaluationStatusEnum.Passed;
        }

        private List<Tuple<RuleEvaluationStatusEnum, string>> NodeRuleInitFuction(WorkspaceModel wm)
        {
            var results = new List<Tuple<RuleEvaluationStatusEnum, string>>();
            foreach (var node in wm.Nodes)
            {
                var evaluationStatus = NodeRuleEvaluateFunction(node, "init");
                if (evaluationStatus == RuleEvaluationStatusEnum.Passed)
                    continue;

                var valueTuple = Tuple.Create(evaluationStatus, node.GUID.ToString());
                results.Add(valueTuple);
            }
            return results;
        }

        private void RightClick(IInputElement element)
        {
            element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right)
            {
                RoutedEvent = Mouse.MouseDownEvent
            });

            element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right)
            {
                RoutedEvent = Mouse.MouseUpEvent
            });

            DispatcherUtil.DoEvents();

            //Wait 3 seconds until the Click Right context menu is opened
            Task.WaitAll(new Task[] { Task.Delay(2000) });
        }

        [Test]
        [Category("UnitTests")]
        public void PortContextMenu_ClosesWhenOwnerWindowIsDeactivated()
        {
            // Open a new workspace.
            ViewModel.NewHomeWorkspaceCommand.Execute(null);
            DispatcherUtil.DoEvents();

            // Grab the WorkspaceView of the new workspace (it must be loaded so it has
            // subscribed to the owner window's Deactivated event).
            var currentWs = View.ChildOfType<WorkspaceView>();
            Assert.IsNotNull(currentWs, "DynamoView does not have any WorkspaceView");
            DispatcherUtil.DoEvents();

            // The port context menu should not be open on a fresh workspace.
            Assert.IsFalse(currentWs.PortContextMenu.IsOpen, "Port context menu should not be open on a new workspace");

            // Open the port context menu popup.
            currentWs.PortContextMenu.IsOpen = true;
            DispatcherUtil.DoEvents();
            Assert.IsTrue(currentWs.PortContextMenu.IsOpen, "Port context menu popup was not opened");

            // Simulate the Dynamo window losing focus (e.g. the user switching to another application).
            var ownerWindow = Window.GetWindow(currentWs);
            Assert.IsNotNull(ownerWindow, "WorkspaceView does not have an owner window");
            RaiseDeactivatedEvent(ownerWindow);
            DispatcherUtil.DoEvents();

            // The port context menu popup must close so it is not left visible on top of other applications.
            Assert.IsFalse(currentWs.PortContextMenu.IsOpen, "Port context menu should close when the owner window is deactivated");
        }

        private static void RaiseDeactivatedEvent(Window window)
        {
            System.Reflection.MethodInfo onDeactivated = typeof(Window).GetMethod("OnDeactivated",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            onDeactivated.Invoke(window, new object[] { EventArgs.Empty });
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenWorkspaceExceedsMaxExportDimensionThenSaveImageIsBlocked()
        {
            // Place nodes far enough apart to exceed the export size limit.
            var firstNode = new DoubleInput { X = 0, Y = 0 };
            var secondNode = new DoubleInput { X = WorkspaceView.MaxExportDimension + 500, Y = 0 };
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(firstNode, false);
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(secondNode, false);
            DispatcherUtil.DoEvents();

            var workspace = View.ChildOfType<WorkspaceView>();
            Assert.IsNotNull(workspace, "WorkspaceView cannot be found");

            // Assert the workspace is flagged as invalid for export.
            Assert.AreEqual(
                WorkspaceView.ExportImageResult.NotValidAsImage,
                workspace.ValidateWorkspaceForExport());

            // Assert the save handler writes no file, reports why, and shows no message itself.
            ViewModel.ToastManager.CloseRealTimeInfoWindow();
            string path = Path.Combine(TempFolder, "oversized-output.png");
            var args = new ImageSaveEventArgs(path);
            ViewModel.OnRequestSaveImage(ViewModel, args);
            DispatcherUtil.DoEvents();
            Assert.IsFalse(args.Success, "The save must be marked as failed when the image would be too large.");
            Assert.AreEqual(WorkspaceView.ExportImageResult.NotValidAsImage, args.ExportResult);
            Assert.False(File.Exists(path));
            Assert.IsFalse(ViewModel.ToastManager.PopupIsVisible, "The save handler must not show a message; callers that raise it directly expect none.");

            // Assert SaveImageCommand writes no file and shows the failure message.
            ViewModel.ToastManager.CloseRealTimeInfoWindow();
            ViewModel.SaveImageCommand.Execute(path);
            DispatcherUtil.DoEvents();
            Assert.False(File.Exists(path));
            Assert.IsTrue(ViewModel.ToastManager.PopupIsVisible, "SaveImageCommand should show the failure message when the write is blocked.");

            // The export-as-image command path must surface a toast notification on failure.
            ViewModel.ToastManager.CloseRealTimeInfoWindow(); // ensure clean starting state
            Assert.IsFalse(ViewModel.ToastManager.PopupIsVisible, "No toast expected before export.");

            ViewModel.ValidateWorkSpaceBeforeToExportAsImageCommand.Execute(null);
            DispatcherUtil.DoEvents();
            Assert.IsTrue( ViewModel.ToastManager.PopupIsVisible, "Expected a toast notification when image export fails as NotValidAsImage.");
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenImageSaveFailsThenMessageMatchesTheReason()
        {
            Assert.AreEqual(WpfResources.CantExportWorkspaceAsImageEmptyMessage,
                DynamoViewModel.GetImageExportFailedMessage(WorkspaceView.ExportImageResult.EmptyDrawing));
            Assert.AreEqual(WpfResources.CantExportWorkspaceAsImageNotValidMessage,
                DynamoViewModel.GetImageExportFailedMessage(WorkspaceView.ExportImageResult.NotValidAsImage));
            Assert.AreEqual(WpfResources.CantExportWorkspaceAsImageSaveFailedMessage,
                DynamoViewModel.GetImageExportFailedMessage(WorkspaceView.ExportImageResult.RenderFailed));
            Assert.AreEqual(WpfResources.CantExportWorkspaceAsImageSaveFailedMessage,
                DynamoViewModel.GetImageExportFailedMessage(WorkspaceView.ExportImageResult.WriteFailed));
            Assert.AreEqual(WpfResources.CantExportWorkspaceAsImageSaveFailedMessage,
                DynamoViewModel.GetImageExportFailedMessage(null));
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenSaveHandlerSucceedsThenNoMessageIsShown()
        {
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(new DoubleInput { X = 0, Y = 0 }, false);
            DispatcherUtil.DoEvents();

            ViewModel.ToastManager.CloseRealTimeInfoWindow();
            var path = Path.Combine(TempFolder, "handler-success.png");
            var args = new ImageSaveEventArgs(path);
            ViewModel.OnRequestSaveImage(ViewModel, args);
            DispatcherUtil.DoEvents();

            Assert.IsTrue(args.Success);
            Assert.AreEqual(WorkspaceView.ExportImageResult.IsValidAsImage, args.ExportResult);
            Assert.IsTrue(File.Exists(path));
            Assert.IsFalse(ViewModel.ToastManager.PopupIsVisible, "The save handler must not show a message; callers that raise it directly expect none.");
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenWorkspaceIsEmptyThenExportIsBlocked()
        {
            var workspace = View.ChildOfType<WorkspaceView>();
            Assert.AreEqual(WorkspaceView.ExportImageResult.EmptyDrawing, workspace.ValidateWorkspaceForExport());

            var path = Path.Combine(TempFolder, "empty.png");
            Assert.AreEqual(WorkspaceView.ExportImageResult.EmptyDrawing, workspace.SaveWorkspaceImage(path));
            Assert.False(File.Exists(path));

            // The export command shows the empty-workspace message instead of opening the save dialog.
            ViewModel.ToastManager.CloseRealTimeInfoWindow();
            ViewModel.ValidateWorkSpaceBeforeToExportAsImageCommand.Execute(null);
            DispatcherUtil.DoEvents();
            Assert.IsTrue(ViewModel.ToastManager.PopupIsVisible, "Expected a toast notification when image export fails as EmptyDrawing.");
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenSaveFailsThenExistingFileIsUntouched()
        {
            var firstNode = new DoubleInput { X = 0, Y = 0 };
            var secondNode = new DoubleInput { X = WorkspaceView.MaxExportDimension + 500, Y = 0 };
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(firstNode, false);
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(secondNode, false);
            DispatcherUtil.DoEvents();

            var path = Path.Combine(TempFolder, "existing.png");
            var original = new byte[] { 1, 2, 3, 4 };
            File.WriteAllBytes(path, original);

            var workspace = View.ChildOfType<WorkspaceView>();
            Assert.AreEqual(WorkspaceView.ExportImageResult.NotValidAsImage, workspace.SaveWorkspaceImage(path));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(path), "A failed save must leave an existing file unchanged.");
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenWorkspaceHasConnectorBeyondNodesThenExportedImageBoundsIncludeConnector()
        {
            // Place the downstream node to the left of the upstream node so the connecting
            // wire bulges horizontally beyond the union of the two node rectangles.
            var upstream = new DoubleInput { X = 1000, Y = 0 };
            var downstream = new CoreNodeModels.Watch() { X = 0, Y = 0 };
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(upstream, false);
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(downstream, false);
            DispatcherUtil.DoEvents();

            var workspace = View.ChildOfType<WorkspaceView>();

            var sizeWithout = ExportAndMeasure(workspace, Path.Combine(TempFolder, "no-connector.png"));

            new ConnectorModel(upstream.OutPorts[0], downstream.InPorts[0], Guid.NewGuid());
            DispatcherUtil.DoEvents();
            var sizeWith = ExportAndMeasure(workspace, Path.Combine(TempFolder, "with-connector.png"));

            // That the whole bend fits, with even margins, is checked by WhenLongWireSetsTheExportEdgeThenImageMarginsAreEven.
            Assert.Greater(sizeWith.Width, sizeWithout.Width, "Exported image should be wider when a connector extends beyond the node bounds.");
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenWireIsHiddenThenItDoesNotGrowExportedImage()
        {
            // Same layout as above: when drawn, the wire bends past both nodes.
            var upstream = new DoubleInput { X = 1000, Y = 0 };
            var downstream = new CoreNodeModels.Watch() { X = 0, Y = 0 };
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(upstream, false);
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(downstream, false);
            var connector = new ConnectorModel(upstream.OutPorts[0], downstream.InPorts[0], Guid.NewGuid());
            DispatcherUtil.DoEvents();

            var workspace = View.ChildOfType<WorkspaceView>();
            var sizeVisible = ExportAndMeasure(workspace, Path.Combine(TempFolder, "wire-visible.png"));

            // A hidden wire is not drawn (opacity 0), so it must not add empty space to the image.
            var connectorViewModel = workspace.ViewModel.Connectors.First(c => c.ConnectorModel.GUID == connector.GUID);
            connectorViewModel.IsHidden = true;
            connectorViewModel.IsTemporarilyDisplayed = false;
            DispatcherUtil.DoEvents();

            var sizeHidden = ExportAndMeasure(workspace, Path.Combine(TempFolder, "wire-hidden.png"));

            Assert.Less(sizeHidden.Width, sizeVisible.Width, "A hidden wire should not widen the exported image.");
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenWorkspaceHasPinBeyondNodesThenExportedImageBoundsIncludePin()
        {
            var workspaceModel = ViewModel.Model.CurrentWorkspace;
            var nodeA = new DoubleInput { X = 50, Y = 50 };
            var nodeB = new CoreNodeModels.Watch { X = 400, Y = 100 };
            workspaceModel.AddAndRegisterNode(nodeA, false);
            workspaceModel.AddAndRegisterNode(nodeB, false);

            var connector = new ConnectorModel(nodeA.OutPorts[0], nodeB.InPorts[0], Guid.NewGuid());
            DispatcherUtil.DoEvents();

            var workspace = View.ChildOfType<WorkspaceView>();
            var sizeWithout = ExportAndMeasure(workspace, Path.Combine(TempFolder, "no-pin.png"));

            var pinX = nodeB.X + nodeB.Width + 100.0;
            var pinY = nodeB.Y - 100.0;
            connector.ConnectorPinModels.Add(new ConnectorPinModel(pinX, pinY, Guid.NewGuid(), connector.GUID));
            DispatcherUtil.DoEvents();

            var pinnedPath = Path.Combine(TempFolder, "with-pin.png");
            var sizeWith = ExportAndMeasure(workspace, pinnedPath);

            // The pin sits right of and above both nodes, so it sets the right and top edges.
            Assert.Greater(sizeWith.Width, sizeWithout.Width, "Exported image should grow to include a connector pin that extends beyond the node bounds.");
            Assert.Greater(sizeWith.Height, sizeWithout.Height, "Exported image should grow upwards to include a connector pin above the nodes.");

            // The wire through the pin already widens the image, so also check that the pin icon itself is not cut off.
            AssertNoEdgeIsClipped(MeasureContentMargins(pinnedPath));
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenPinIsHiddenThenItDoesNotGrowExportedImage()
        {
            var workspaceModel = ViewModel.Model.CurrentWorkspace;
            var nodeA = new DoubleInput { X = 50, Y = 50 };
            var nodeB = new CoreNodeModels.Watch { X = 400, Y = 100 };
            workspaceModel.AddAndRegisterNode(nodeA, false);
            workspaceModel.AddAndRegisterNode(nodeB, false);

            var connector = new ConnectorModel(nodeA.OutPorts[0], nodeB.InPorts[0], Guid.NewGuid());
            DispatcherUtil.DoEvents();

            // Same placement as above: right of and above both nodes.
            var pin = new ConnectorPinModel(nodeB.X + nodeB.Width + 100.0, nodeB.Y - 100.0, Guid.NewGuid(), connector.GUID);
            connector.ConnectorPinModels.Add(pin);
            DispatcherUtil.DoEvents();

            var workspace = View.ChildOfType<WorkspaceView>();
            var sizeVisible = ExportAndMeasure(workspace, Path.Combine(TempFolder, "pin-visible.png"));

            // Hiding the wire hides its pins. Once the wire is not temporarily shown, the pin is drawn at opacity 0.
            var connectorViewModel = workspace.ViewModel.Connectors.First(c => c.ConnectorModel.GUID == connector.GUID);
            connectorViewModel.IsHidden = true;
            connectorViewModel.IsTemporarilyDisplayed = false;
            DispatcherUtil.DoEvents();

            var pinViewModel = workspace.ViewModel.Pins.First(p => p.Model.GUID == pin.GUID);
            Assert.IsTrue(pinViewModel.IsHidden && !pinViewModel.IsTemporarilyVisible, "Test setup: the pin should be hidden and not temporarily shown.");

            var sizeHidden = ExportAndMeasure(workspace, Path.Combine(TempFolder, "pin-hidden.png"));

            Assert.Less(sizeHidden.Width, sizeVisible.Width, "A hidden pin should not widen the exported image.");
            Assert.Less(sizeHidden.Height, sizeVisible.Height, "A hidden pin should not make the exported image taller.");
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenWorkspaceChangesAfterValidationThenSavedImageShowsCurrentState()
        {
            var workspaceModel = ViewModel.Model.CurrentWorkspace;
            var nodeA = new DoubleInput { X = 0, Y = 0 };
            var nodeB = new DoubleInput { X = 600, Y = 0 };
            workspaceModel.AddAndRegisterNode(nodeA, false);
            workspaceModel.AddAndRegisterNode(nodeB, false);
            DispatcherUtil.DoEvents();

            var workspace = View.ChildOfType<WorkspaceView>();
            var twoNodeSize = ExportAndMeasure(workspace, Path.Combine(TempFolder, "two-nodes.png"));

            Assert.AreEqual(WorkspaceView.ExportImageResult.IsValidAsImage, workspace.ValidateWorkspaceForExport());

            // A change made while the save dialog is open, e.g. by automation.
            workspaceModel.RemoveAndDisposeNode(nodeB);
            DispatcherUtil.DoEvents();

            var path = Path.Combine(TempFolder, "after-change.png");
            Assert.AreEqual(WorkspaceView.ExportImageResult.IsValidAsImage, workspace.SaveWorkspaceImage(path));

            int savedWidth;
            using (var fs = File.OpenRead(path))
            {
                savedWidth = BitmapFrame.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).PixelWidth;
            }

            Assert.Less(savedWidth, (int)twoNodeSize.Width, "The saved image should show the workspace as it is when saved.");
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenWorkspaceGrowsPastLimitAfterValidationThenSaveFails()
        {
            var workspaceModel = ViewModel.Model.CurrentWorkspace;
            var nodeA = new DoubleInput { X = 0, Y = 0 };
            var nodeB = new DoubleInput { X = 600, Y = 0 };
            workspaceModel.AddAndRegisterNode(nodeA, false);
            workspaceModel.AddAndRegisterNode(nodeB, false);
            DispatcherUtil.DoEvents();

            var workspace = View.ChildOfType<WorkspaceView>();
            Assert.AreEqual(WorkspaceView.ExportImageResult.IsValidAsImage, workspace.ValidateWorkspaceForExport());

            // A change made while the save dialog is open, e.g. by automation.
            nodeB.X = WorkspaceView.MaxExportDimension + 500;
            DispatcherUtil.DoEvents();

            var path = Path.Combine(TempFolder, "grown-past-limit.png");
            Assert.AreEqual(WorkspaceView.ExportImageResult.NotValidAsImage, workspace.SaveWorkspaceImage(path));
            Assert.False(File.Exists(path));
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenImageFileCannotBeWrittenThenSaveReportsWriteFailed()
        {
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(new DoubleInput { X = 0, Y = 0 }, false);
            DispatcherUtil.DoEvents();

            var path = Path.Combine(TempFolder, "locked.png");
            using (new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                var args = new ImageSaveEventArgs(path);
                ViewModel.OnRequestSaveImage(ViewModel, args);

                Assert.IsFalse(args.Success, "The save must be marked as failed when the file cannot be written.");
                Assert.AreEqual(WorkspaceView.ExportImageResult.WriteFailed, args.ExportResult);
            }
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenSaveCalledWithoutValidationThenImageIsWritten()
        {
            var workspaceModel = ViewModel.Model.CurrentWorkspace;
            workspaceModel.AddAndRegisterNode(new DoubleInput { X = 0, Y = 0 }, false);
            DispatcherUtil.DoEvents();

            var workspace = View.ChildOfType<WorkspaceView>();
            var path = Path.Combine(TempFolder, "without-validation.png");

            Assert.AreEqual(WorkspaceView.ExportImageResult.IsValidAsImage, workspace.SaveWorkspaceImage(path));
            Assert.IsTrue(File.Exists(path), "A save without the validation step should still write an image.");
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenExportedNodeDrawsOutsideItsStoredPositionThenNoEdgeIsClipped()
        {
            // Parts of a node (its ports) are drawn outside the node's stored position.
            // Margins are not checked for evenness: each port has an invisible snapping area
            // that sticks out past it, so one side of a node always has extra empty space.
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(new DoubleInput { X = 200, Y = 150 }, false);
            DispatcherUtil.DoEvents();

            var workspace = View.ChildOfType<WorkspaceView>();
            var path = Path.Combine(TempFolder, "node-margins.png");
            ExportAndMeasure(workspace, path);

            AssertNoEdgeIsClipped(MeasureContentMargins(path));
        }

        [Test]
        [Category("DynamoUI")]
        public void WhenLongWireSetsTheExportEdgeThenLeftAndRightMarginsAreEven()
        {
            // The wire bends past the nodes, so it sets the left and right edges of the image.
            var upstream = new DoubleInput { X = 1000, Y = 0 };
            var downstream = new CoreNodeModels.Watch() { X = 0, Y = 0 };
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(upstream, false);
            ViewModel.Model.CurrentWorkspace.AddAndRegisterNode(downstream, false);
            new ConnectorModel(upstream.OutPorts[0], downstream.InPorts[0], Guid.NewGuid());
            DispatcherUtil.DoEvents();

            var workspace = View.ChildOfType<WorkspaceView>();
            var path = Path.Combine(TempFolder, "wire-margins.png");
            ExportAndMeasure(workspace, path);

            // Only the left and right edges are checked, because the wire sets those. The top and
            // bottom are set by the nodes, and a node's warning or info bubble is drawn above it but
            // is deliberately not measured (see the InfoBubbleView note in WorkspaceView.TryGetRenderBounds).
            var margins = MeasureContentMargins(path);
            const double minimumMargin = 8;
            const double maximumMarginDifference = 12;

            Assert.GreaterOrEqual(margins.Left, minimumMargin, "Left side of the export is clipped.");
            Assert.GreaterOrEqual(margins.Right, minimumMargin, "Right side of the export is clipped.");
            Assert.Less(Math.Abs(margins.Left - margins.Right), maximumMarginDifference, "Left and right margins should match.");
        }

        private static void AssertNoEdgeIsClipped(System.Windows.Thickness margins)
        {
            // The export pads 10px. A clipped edge falls below that.
            const double minimumMargin = 8;

            Assert.GreaterOrEqual(margins.Left, minimumMargin, "Left side of the export is clipped.");
            Assert.GreaterOrEqual(margins.Right, minimumMargin, "Right side of the export is clipped.");
            Assert.GreaterOrEqual(margins.Top, minimumMargin, "Top of the export is clipped.");
            Assert.GreaterOrEqual(margins.Bottom, minimumMargin, "Bottom of the export is clipped.");
        }

        private static Thickness MeasureContentMargins(string path)
        {
            using (var fs = File.OpenRead(path))
            {
                BitmapSource source = BitmapFrame.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                if (source.Format != PixelFormats.Bgra32 && source.Format != PixelFormats.Pbgra32)
                {
                    source = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                }

                int width = source.PixelWidth;
                int height = source.PixelHeight;
                const int bytesPerPixel = 4;
                int stride = width * bytesPerPixel;
                var pixels = new byte[stride * height];
                source.CopyPixels(pixels, stride, 0);

                int minX = width;
                int minY = height;
                int maxX = -1;
                int maxY = -1;
                for (int y = 0; y < height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < width; x++)
                    {
                        if (pixels[row + x * bytesPerPixel + 3] < 16) continue;

                        if (x < minX) minX = x;
                        if (y < minY) minY = y;
                        if (x > maxX) maxX = x;
                        if (y > maxY) maxY = y;
                    }
                }

                Assert.GreaterOrEqual(maxX, 0, "Exported image should contain visible content.");
                return new System.Windows.Thickness(minX, minY, width - 1 - maxX, height - 1 - maxY);
            }
        }

        private Size ExportAndMeasure(WorkspaceView workspace, string path)
        {
            Assert.AreEqual(WorkspaceView.ExportImageResult.IsValidAsImage, workspace.ValidateWorkspaceForExport());
            Assert.AreEqual(WorkspaceView.ExportImageResult.IsValidAsImage, workspace.SaveWorkspaceImage(path));

            using (var fs = File.OpenRead(path))
            {
                var frame = BitmapFrame.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                return new Size(frame.PixelWidth, frame.PixelHeight);
            }
        }
    }
}
