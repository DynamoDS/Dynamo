using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Controls;
using Dynamo.Configuration;
using Dynamo.Graph.Nodes;
using Dynamo.Graph.Workspaces;
using Dynamo.Models;
using Dynamo.Utilities;
using Dynamo.ViewModels;
using Dynamo.Wpf.Controls;
using Dynamo.Wpf.ViewModels.Core;
using Dynamo.Wpf.Views;
using NUnit.Framework;
using DynamoMLDataPipeline;
using Dynamo.Wpf.UI;
using Dynamo.Wpf.UI.GuidedTour;
using DynamoCoreWpfTests.Utility;


namespace DynamoCoreWpfTests
{
    public class DynamoViewTests : DynamoTestUIBase
    {
        // adapted from: NodeViewTests.cs

        protected override void GetLibrariesToPreload(List<string> libraries)
        {
            libraries.Add("FunctionObject.ds");
            libraries.Add("BuiltIn.ds");
            libraries.Add("FFITarget.dll");
        }

        [Test]
        public void FooterNotificationControlTest()
        {
            // Arrange
            Open(@"UI\ZoomNodeColorStates.dyn");
            var workspace = ViewModel.Model.CurrentWorkspace as HomeWorkspaceModel;
            Debug.Assert(workspace != null, nameof(workspace) + " != null");
            workspace.Run();

            List<NodeModel> errorNodes = ViewModel.Model.CurrentWorkspace.Nodes.ToList().FindAll(n => n.State == ElementState.Error);
            List<NodeModel> warningNodes = ViewModel.Model.CurrentWorkspace.Nodes.ToList().FindAll(n => n.State == ElementState.Warning || n.State == ElementState.PersistentWarning);

            // We should have 3 nodes in Error state and 3 nodes in Warning state
            Assert.AreEqual(3, warningNodes.Count());
            Assert.AreEqual(3, errorNodes.Count());

            NotificationsControl notificationsControl = View.ChildOfType<NotificationsControl>();
            Debug.Assert(notificationsControl != null, nameof(notificationsControl) + " != null");

            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

            // Check if the run message indicates error
            Assert.AreEqual(notificationsControl.runNotificationTextBlock.Text, "Run completed with errors.");

            ItemCollection items = notificationsControl.footerIconItemsControl.Items;

            // We should have 3 FooterIconItems, 1 for error, 1 for warning, and 1 for Info
            Assert.AreEqual(items.Count, 3);

            // The first item should be the Error, the second should be the Warning
            Assert.AreEqual((items[0] as FooterNotificationItem).NotificationCount, 3);
            Assert.AreEqual((items[0] as FooterNotificationItem).NotificationImage, "/DynamoCoreWpf;component/UI/Images/error.png");

            Assert.AreEqual((items[1] as FooterNotificationItem).NotificationCount, 3);
            Assert.AreEqual((items[1] as FooterNotificationItem).NotificationImage, "/DynamoCoreWpf;component/UI/Images/warning_16px.png");

            errorNodes.ForEach(en => (workspace as WorkspaceModel).RemoveAndDisposeNode(en, true));
            workspace.Run();

            // Check if the run message indicates warning
            Assert.AreEqual(notificationsControl.runNotificationTextBlock.Text, "Run completed with warnings.");

            // After deleting all Error nodes, the counter should get to 0 
            Assert.AreEqual((items[0] as FooterNotificationItem).NotificationCount, 0);

            warningNodes.ForEach(wn => (workspace as WorkspaceModel).RemoveAndDisposeNode(wn, true));
            workspace.Run();

            // Check if the run message indicates OK
            Assert.AreEqual(notificationsControl.runNotificationTextBlock.Text, "Run completed.");

            // After deleting all Warning nodes, the counter should get to 0 
            Assert.AreEqual((items[1] as FooterNotificationItem).NotificationCount, 0);
        }

        [Test]
        public void OpeningWorkspaceWithTrustWarning()
        {
            // Open workspace with test mode as false, to verify trust warning.
            DynamoModel.IsTestMode = false;
            // Exercise the post-load warning used when the pre-load preview prompt cannot be shown.
            ViewModel.TrustedLocationPrompt = _ => (DynamoViewModel.TrustedLocationPromptResult.NotShown, false, null);
            Open(@"core\CustomNodes\TestAdd.dyn");
            Assert.IsTrue(ViewModel.FileTrustViewModel.ShowWarningPopup);
            Assert.IsTrue(ViewModel.HomeSpace.RunSettings.ForceBlockRun);

            // Close workspace
            Assert.IsTrue(ViewModel.CloseHomeWorkspaceCommand.CanExecute(null));
            ViewModel.CloseHomeWorkspaceCommand.Execute(null);

            // Asert that the warning popup is closed, when the workspace is closed.
            Assert.IsFalse(ViewModel.FileTrustViewModel.ShowWarningPopup);
            Assert.IsFalse(ViewModel.HomeSpace.RunSettings.ForceBlockRun);
            DynamoModel.IsTestMode = true;
        }

        [Test]
        public void TestHomeWorkspaceClosedBeforeCustomNode()
        {
            Open(@"core\CustomNodes\TestAdd.dyn");

            Open(@"core\CustomNodes\add.dyf");

            ViewModel.UIDispatcher.Invoke(new Action(() =>
            {
                DynamoModel.SwitchTabCommand switchCommand =
                    new DynamoModel.SwitchTabCommand(0);

                ViewModel.ExecuteCommand(switchCommand);
            }));
            Assert.AreEqual(ViewModel.Model.Workspaces.Count(), 2);

            DynamoModel.IsTestMode = false;
            ViewModel.CloseHomeWorkspaceCommand.Execute(null);
            DynamoModel.IsTestMode = true;

            //the workspace count is still 2, since the homeworkspace was replaced by default workspace,
            //and second is custom workspace that is still open.
            Assert.AreEqual(ViewModel.Model.Workspaces.Count(), 2);

            //assert that save button is still enabled
            Assert.IsTrue(View.saveButton.IsEnabled);
        }

        /// <summary>
        /// Asserts that the File menu's Save/Save As MenuItems are bound to the expected commands
        /// and that IsEnabled reflects the live CanExecute() -- this is the actual regression
        /// surface for DYN-10717 (the menu items had a hardcoded IsEnabled="False" in XAML that
        /// never tracked CanExecute at all).
        /// </summary>
        private void AssertSaveMenuItemsReflectCanExecute()
        {
            DispatcherUtil.DoEvents();

            Assert.AreSame(ViewModel.ShowSaveDialogIfNeededAndSaveResultCommand, View.saveThisButton.Command,
                "saveThisButton is not bound to ShowSaveDialogIfNeededAndSaveResultCommand");
            Assert.AreSame(ViewModel.ShowSaveDialogAndSaveResultCommand, View.saveButton.Command,
                "saveButton is not bound to ShowSaveDialogAndSaveResultCommand");

            var expectedSave = ViewModel.ShowSaveDialogIfNeededAndSaveResultCommand.CanExecute(null);
            var expectedSaveAs = ViewModel.ShowSaveDialogAndSaveResultCommand.CanExecute(null);

            Assert.AreEqual(expectedSave, View.saveThisButton.IsEnabled,
                $"saveThisButton.IsEnabled ({View.saveThisButton.IsEnabled}) does not reflect ShowSaveDialogIfNeededAndSaveResultCommand.CanExecute() ({expectedSave})");
            Assert.AreEqual(expectedSaveAs, View.saveButton.IsEnabled,
                $"saveButton.IsEnabled ({View.saveButton.IsEnabled}) does not reflect ShowSaveDialogAndSaveResultCommand.CanExecute() ({expectedSaveAs})");
        }

        [Test]
        public void WhenDynamoLaunchesThenSaveAsIsEnabledButSaveIsDisabledUntilDirty()
        {
            // Regression test for DYN-10717: Save/Save As enablement is driven by a shared CanExecute (menu, hotkey, toolbar all in sync), with "Save" additionally gated on the workspace's dirty flag.
            Assert.IsFalse(ViewModel.ShowSaveDialogIfNeededAndSaveResultCommand.CanExecute(null));
            Assert.IsTrue(ViewModel.ShowSaveDialogAndSaveResultCommand.CanExecute(null));
            AssertSaveMenuItemsReflectCanExecute();

            ViewModel.HomeSpace.HasUnsavedChanges = true;

            Assert.IsTrue(ViewModel.ShowSaveDialogIfNeededAndSaveResultCommand.CanExecute(null));
            AssertSaveMenuItemsReflectCanExecute();
        }

        [Test]
        public void WhenLastWorkspaceIsClosedThenSaveMenuItemsAreDisabled()
        {
            // Regression test for DYN-10717: closing the only open workspace shows the Start Page, where Save/Save As are intentionally disabled (this is not the bug; the bug was menu/hotkey/toolbar disagreeing with each other).
            var wasTestMode = DynamoModel.IsTestMode;
            try
            {
                DynamoModel.IsTestMode = false;
                ViewModel.CloseHomeWorkspaceCommand.Execute(null);
            }
            finally
            {
                DynamoModel.IsTestMode = wasTestMode;
            }

            Assert.IsTrue(ViewModel.ShowStartPage);
            Assert.IsFalse(ViewModel.ShowSaveDialogIfNeededAndSaveResultCommand.CanExecute(null));
            Assert.IsFalse(ViewModel.ShowSaveDialogAndSaveResultCommand.CanExecute(null));
            AssertSaveMenuItemsReflectCanExecute();
        }

        [Test]
        public void WhenGuidedTourIsActiveThenSaveMenuItemsAreDisabledUntilExit()
        {
            // Regression test for DYN-10717: Save/Save As must be disabled while a guided tour is active (via GuideFlowEvents.IsAnyGuideActive), and re-enabled once it ends.
            ViewModel.HomeSpace.HasUnsavedChanges = true;
            Assert.IsTrue(ViewModel.ShowSaveDialogIfNeededAndSaveResultCommand.CanExecute(null));
            Assert.IsTrue(ViewModel.ShowSaveDialogAndSaveResultCommand.CanExecute(null));
            AssertSaveMenuItemsReflectCanExecute();

            try
            {
                GuideFlowEvents.OnGuidedTourStart("test");

                Assert.IsFalse(ViewModel.ShowSaveDialogIfNeededAndSaveResultCommand.CanExecute(null));
                Assert.IsFalse(ViewModel.ShowSaveDialogAndSaveResultCommand.CanExecute(null));
                AssertSaveMenuItemsReflectCanExecute();
            }
            finally
            {
                GuideFlowEvents.OnGuidedTourFinish("test");
            }

            Assert.IsTrue(ViewModel.ShowSaveDialogIfNeededAndSaveResultCommand.CanExecute(null));
            Assert.IsTrue(ViewModel.ShowSaveDialogAndSaveResultCommand.CanExecute(null));
            AssertSaveMenuItemsReflectCanExecute();
        }

        [Test]
        public void ElementBinding_SaveAs()
        {
            var prebindingPathInTestDir = @"core\callsite\trace_test-prebinding.dyn";
            var prebindingPath = Path.Combine(GetTestDirectory(ExecutingDirectory), prebindingPathInTestDir);

            var pathInTestsDir = @"core\callsite\trace_test.dyn";
            var filePath = Path.Combine(TempFolder, pathInTestsDir);
            Directory.CreateDirectory(Path.GetDirectoryName(filePath));

            // Always start with a fresh workspace with no binding data for this test.
            File.Copy(prebindingPath, filePath, true);
            ViewModel.OpenCommand.Execute(filePath);
            Run();

            // Assert that the node doesn't have trace data the first time it's run.
            var hasTraceData = Model.CurrentWorkspace.Nodes.FirstOrDefault(x =>
                x.Name == "IncrementerTracedClass.WasCreatedWithTrace");
            Assert.AreEqual(false, hasTraceData.CachedValue.Data);

            // Saving the workspace after a run serializes trace data to the DYN.
            ViewModel.SaveCommand.Execute(null);

            DynamoUtilities.PathHelper.isValidJson(filePath, out string fileContents, out Exception ex);
            var obj = DSCore.Data.ParseJSON(fileContents) as Dictionary<string, object>;
            Assert.AreEqual(1, (obj["Bindings"] as IEnumerable<object>).Count());

            var saveAsPathInTestDir = @"core\callsite\trace_test2.dyn";
            var saveAsPath = Path.Combine(TempFolder, saveAsPathInTestDir);
            Directory.CreateDirectory(Path.GetDirectoryName(saveAsPath));

            // SaveAs current workspace, close workspace.
            ViewModel.SaveAsCommand.Execute(saveAsPath);
            ViewModel.CloseHomeWorkspaceCommand.Execute(null);

            ViewModel.OpenCommand.Execute(saveAsPath);

            // Assert saved as file doesn't have binding data after open.
            DynamoUtilities.PathHelper.isValidJson(saveAsPath, out fileContents, out ex);
            obj = DSCore.Data.ParseJSON(fileContents) as Dictionary<string, object>;
            Assert.AreEqual(0, (obj["Bindings"] as IEnumerable<object>).Count());

            File.Delete(filePath);
            File.Delete(saveAsPath);
        }

        [Test]
        public void TestToastNotificationClosingBehavior()
        {
            var preferencesWindow = new PreferencesView(View);
            preferencesWindow.Show();
            string selectedLanguage = (string)((ComboBox)preferencesWindow.FindName("LanguageCmb")).SelectedItem;
            var english = Configurations.SupportedLocaleDic.FirstOrDefault(x => x.Value == "en-US").Key;
            var spanish = Configurations.SupportedLocaleDic.FirstOrDefault(x => x.Value == "es-ES").Key;
            ViewModel.PreferencesViewModel.SelectedLanguage = selectedLanguage == english ? spanish : english;

            ViewModel.HomeSpace.HasUnsavedChanges = false;
            if (View.IsLoaded)
                View.Close();

            if (ViewModel != null)
            {
                var shutdownParams = new DynamoViewModel.ShutdownParams(
                    shutdownHost: false, allowCancellation: false);

                ViewModel.PerformShutdownSequence(shutdownParams);
            }

            bool isToastNotificationVisible = (bool)(ViewModel.ToastManager?.PopupIsVisible);
            Assert.IsFalse(isToastNotificationVisible);
        }

        [Category("Failure")]
        // Terms of use test on workspace close event.
        [Test]
        public void TestTOUWorkspaceClose()
        {
            // Open workspace with test mode as false, to verify trust warning.
            DynamoModel.IsTestMode = false;
            Open(@"core\watch\WatchDictionary.dyn");
            ViewModel.PreferenceSettings.IsMLAutocompleteTOUApproved = false;

            // Close workspace
            Assert.IsTrue(ViewModel.CloseHomeWorkspaceCommand.CanExecute(null));
            ViewModel.CloseHomeWorkspaceCommand.Execute(null);

            Assert.IsFalse(ViewModel.MLDataPipelineExtension.DynamoMLDataPipeline.isWorkspaceSharedWithML);

            //reopen
            Open(@"core\watch\WatchDictionary.dyn");
            ViewModel.PreferenceSettings.IsMLAutocompleteTOUApproved = true;

            // Close workspace
            Assert.IsTrue(ViewModel.CloseHomeWorkspaceCommand.CanExecute(null));
            ViewModel.CloseHomeWorkspaceCommand.Execute(null);

            Assert.IsTrue(ViewModel.MLDataPipelineExtension.DynamoMLDataPipeline.isWorkspaceSharedWithML);
        }

        [Test]
        public void TestToastAutoCloses()
        {
            // Create a toast
            ViewModel.UIDispatcher.Invoke(() =>
            {
                ViewModel.ToastManager.CreateRealTimeInfoWindow(
                    content: "Test sticky toast",
                    stayOpen: true);
            });

            // It should be visible immediately
            Assert.IsTrue(ViewModel.ToastManager.PopupIsVisible, "Toast should be visible right after showing.");

            // Pump the dispatcher for a little longer than the set auto-close time
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var waitTime = TimeSpan.FromSeconds(ToastManager.AutoCloseSeconds + 2);

            while (sw.Elapsed < waitTime)
            {
                ViewModel.UIDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                System.Threading.Thread.Sleep(10);
            }

            // Toast should have auto-closed
            Assert.IsFalse(ViewModel.ToastManager.PopupIsVisible, "Toast should auto-close.");
        }

        #region DYN-9106: saved-files toast

        private static List<System.Windows.Documents.Hyperlink> GetLinks(Dynamo.Wpf.Views.GuidedTour.RealTimeInfoWindow window)
        {
            return window.MessageTextBlock.Inlines.OfType<System.Windows.Documents.Hyperlink>().ToList();
        }

        private static string GetLinkText(System.Windows.Documents.Hyperlink link)
        {
            return ((System.Windows.Documents.Run)link.Inlines.FirstInline).Text;
        }

        private static string[] CreateSavedFilePaths(int count)
        {
            return Enumerable.Range(1, count).Select(i => string.Format(@"C:\Output\file{0}.xlsx", i)).ToArray();
        }

        [Test]
        public void WhenOneFileIsSavedThenToastShowsOneLinkWithoutOpenAll()
        {
            // Arrange
            var window = new Dynamo.Wpf.Views.GuidedTour.RealTimeInfoWindow();
            var filePath = @"C:\Output\costs.xlsx";

            // Act
            window.SetSavedFilesMessage("message", new[] { filePath }, ToastManager.SavedFilesToastMaxLinks);

            // Assert - the file name is shown, the full path is the tooltip, and there is no "Open all"
            var links = GetLinks(window);
            Assert.AreEqual(1, links.Count);
            Assert.AreEqual("costs.xlsx", GetLinkText(links[0]));
            Assert.AreEqual(filePath, links[0].ToolTip);
        }

        [Test]
        public void WhenSeveralFilesAreSavedThenToastShowsALinkPerFileAndOpenAll()
        {
            // Arrange
            var window = new Dynamo.Wpf.Views.GuidedTour.RealTimeInfoWindow();
            var files = CreateSavedFilePaths(3);

            // Act
            window.SetSavedFilesMessage("message", files, ToastManager.SavedFilesToastMaxLinks);

            // Assert - three file links in the given order, then "Open all"
            var linkTexts = GetLinks(window).Select(GetLinkText).ToList();
            CollectionAssert.AreEqual(
                new[] { "file1.xlsx", "file2.xlsx", "file3.xlsx", Dynamo.Wpf.Properties.Resources.SavedFilesToastOpenAll },
                linkTexts);
        }

        [Test]
        public void WhenMoreFilesThanTheLimitAreSavedThenExtraFilesAreSummarized()
        {
            // Arrange
            var window = new Dynamo.Wpf.Views.GuidedTour.RealTimeInfoWindow();
            var files = CreateSavedFilePaths(ToastManager.SavedFilesToastMaxLinks + 2);
            var expectedSummary = string.Format(Dynamo.Wpf.Properties.Resources.SavedFilesToastMoreFiles, 2);

            // Act
            window.SetSavedFilesMessage("message", files, ToastManager.SavedFilesToastMaxLinks);

            // Assert - only the first five files get links, plus "Open all"; the rest are summarized
            Assert.AreEqual(ToastManager.SavedFilesToastMaxLinks + 1, GetLinks(window).Count);
            Assert.IsTrue(window.MessageTextBlock.Inlines.OfType<System.Windows.Documents.Run>().Any(r => r.Text == expectedSummary));
        }

        [Test]
        public void WhenFilesAreReportedAfterARunThenSavedFilesToastIsShown()
        {
            // Act
            Model.OnRequestSavedFilesNotification(new[] { @"C:\Output\costs.xlsx" });
            DispatcherUtil.DoEvents();

            // Assert
            Assert.IsTrue(ViewModel.ToastManager.PopupIsVisible);
        }

        [Test]
        public void WhenSavedFilesToastIsShownThenItDoesNotCloseAutomatically()
        {
            // Arrange
            Model.OnRequestSavedFilesNotification(new[] { @"C:\Output\costs.xlsx" });

            // Act - wait longer than the time after which other toasts close themselves;
            // stop early only if the saved-files toast closes
            DispatcherUtil.DoEventsLoop(() => !ViewModel.ToastManager.PopupIsVisible,
                timeoutSeconds: ToastManager.AutoCloseSeconds + 2);

            // Assert
            Assert.IsTrue(ViewModel.ToastManager.PopupIsVisible, "The saved-files toast should stay open until the user closes it.");
        }

        [Test]
        public void WhenAnotherToastIsShowingThenSavedFilesToastWaitsForIt()
        {
            // Arrange - another feature's toast is on screen
            ViewModel.ToastManager.CreateRealTimeInfoWindow("Another feature's message", stayOpen: true);
            ViewModel.ToastManager.ShowSavedFilesToast(new[] { @"C:\Output\costs.xlsx" }, null);

            // Act - the other toast closes. If the saved-files toast had replaced it,
            // this would close the saved-files toast and nothing would be left on screen.
            ViewModel.ToastManager.CloseRealTimeInfoWindow();
            DispatcherUtil.DoEventsLoop(() => ViewModel.ToastManager.PopupIsVisible, timeoutSeconds: 10);

            // Assert - the saved-files toast appeared once the other toast had closed
            Assert.IsTrue(ViewModel.ToastManager.PopupIsVisible);
        }

        [Test]
        public void WhenAnotherToastClosesByItselfThenSavedFilesToastAppears()
        {
            // Arrange - another feature's "stay open" toast is on screen, and nobody closes it by hand
            ViewModel.ToastManager.CreateRealTimeInfoWindow("Another feature's message", stayOpen: true);
            ViewModel.ToastManager.ShowSavedFilesToast(new[] { @"C:\Output\costs.xlsx" }, null);
            Assert.IsNull(ViewModel.ToastManager.SavedFilesPopup, "Precondition: the saved-files toast is waiting.");

            // Act - wait for the other toast's auto-close timer
            DispatcherUtil.DoEventsLoop(() => ViewModel.ToastManager.SavedFilesPopup?.IsOpen == true,
                timeoutSeconds: ToastManager.AutoCloseSeconds + 5);

            // Assert - the saved-files toast appeared without anyone closing the other toast.
            // If this fails, a toast no longer closes by itself, so the notice could wait forever (see ShowSavedFilesToast).
            Assert.IsNotNull(ViewModel.ToastManager.SavedFilesPopup);
            Assert.IsTrue(ViewModel.ToastManager.SavedFilesPopup.IsOpen);
        }

        [Test]
        public void WhenANewGraphIsCreatedThenSavedFilesToastCloses()
        {
            // Arrange
            Model.OnRequestSavedFilesNotification(new[] { @"C:\Output\costs.xlsx" });
            DispatcherUtil.DoEvents();
            Assert.IsTrue(ViewModel.ToastManager.PopupIsVisible, "Precondition: the saved-files toast is shown.");

            // Act
            Model.ClearCurrentWorkspace();
            DispatcherUtil.DoEvents();

            // Assert - files from the previous graph are no longer offered
            Assert.IsFalse(ViewModel.ToastManager.PopupIsVisible);
        }

        [Test]
        public void WhenSavedFilesToastIsOpenAndAnotherRunSavesFilesThenTheSameToastIsUpdated()
        {
            // Arrange
            Model.OnRequestSavedFilesNotification(new[] { @"C:\Output\first.xlsx" });
            var firstPopup = ViewModel.ToastManager.SavedFilesPopup;

            // Act - a second run while the toast is still open (as in Automatic mode)
            Model.OnRequestSavedFilesNotification(new[] { @"C:\Output\second.xlsx" });
            var secondPopup = ViewModel.ToastManager.SavedFilesPopup;

            // Assert - the same toast is reused (no close-and-reopen flicker) and lists both files, newest first
            Assert.AreSame(firstPopup, secondPopup);
            Assert.IsTrue(secondPopup.IsOpen);
            CollectionAssert.AreEqual(
                new[] { "second.xlsx", "first.xlsx", Dynamo.Wpf.Properties.Resources.SavedFilesToastOpenAll },
                GetLinks(secondPopup).Select(GetLinkText).ToList());
        }

        [Test]
        public void WhenUserClosesSavedFilesToastThenNextRunStartsANewToastWithANewList()
        {
            // Arrange
            Model.OnRequestSavedFilesNotification(new[] { @"C:\Output\first.xlsx" });
            var firstPopup = ViewModel.ToastManager.SavedFilesPopup;
            firstPopup.CloseButton.RaiseEvent(
                new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            // Act
            Model.OnRequestSavedFilesNotification(new[] { @"C:\Output\second.xlsx" });
            var secondPopup = ViewModel.ToastManager.SavedFilesPopup;

            // Assert - a new toast that lists only the file from the latest run
            Assert.AreNotSame(firstPopup, secondPopup);
            CollectionAssert.AreEqual(new[] { "second.xlsx" }, GetLinks(secondPopup).Select(GetLinkText).ToList());
        }

        [Test]
        public void WhenOpenAllFailsForSeveralFilesThenEveryFailureIsListed()
        {
            // Arrange - two files that do not exist
            var window = new Dynamo.Wpf.Views.GuidedTour.RealTimeInfoWindow();
            var files = CreateMissingFilePaths("first.xlsx", "second.xlsx");
            window.SetSavedFilesMessage("message", files, ToastManager.SavedFilesToastMaxLinks);

            // Act - click "Open all" (the last link)
            ClickLink(GetLinks(window).Last());

            // Assert - one line per file that could not be opened
            var notFound = Dynamo.Wpf.Properties.Resources.SavedFilesToastFileNotFound;
            CollectionAssert.AreEqual(
                new[] { string.Format(notFound, "first.xlsx"), string.Format(notFound, "second.xlsx") },
                GetStatusLines(window));
        }

        [Test]
        public void WhenOpenAllIsClickedAgainThenFailuresAreNotRepeated()
        {
            // Arrange
            var window = new Dynamo.Wpf.Views.GuidedTour.RealTimeInfoWindow();
            var files = CreateMissingFilePaths("first.xlsx", "second.xlsx");
            window.SetSavedFilesMessage("message", files, ToastManager.SavedFilesToastMaxLinks);
            var openAll = GetLinks(window).Last();

            // Act - click "Open all" twice
            ClickLink(openAll);
            ClickLink(openAll);

            // Assert - still one line per failing file
            Assert.AreEqual(2, GetStatusLines(window).Count);
        }

        private static List<string> GetStatusLines(Dynamo.Wpf.Views.GuidedTour.RealTimeInfoWindow window)
        {
            return window.MessageTextBlock.Inlines.OfType<System.Windows.Documents.Run>()
                .Where(r => r.FontStyle == System.Windows.FontStyles.Italic)
                .Select(r => r.Text)
                .ToList();
        }

        private static void ClickLink(System.Windows.Documents.Hyperlink link)
        {
            link.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Documents.Hyperlink.ClickEvent));
        }

        private static string[] CreateMissingFilePaths(params string[] fileNames)
        {
            var missingFolder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            return fileNames.Select(name => Path.Combine(missingFolder, name)).ToArray();
        }

        #endregion
    }
}
