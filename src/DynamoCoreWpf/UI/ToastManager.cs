using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls.Primitives;
using Dynamo.Wpf.UI.GuidedTour;
using Dynamo.Wpf.Views.GuidedTour;
using System.Windows.Threading;

namespace Dynamo.Wpf.UI
{
    public class ToastManager
    {

        //The popup will be shown at the top-right section of the Dynamo window (at the left side of the statusBarPanel element)
        //The VerticalOffset is used to move vertically the popup (using as a reference the statusBarPanel position)
        private const double VerticalOffset = 10;
        //The HorizontalOffset is used to move horizontally the popup (using as a reference the statusBarPanel position)
        private const double HorizontalOffset = 110;
        internal const int AutoCloseSeconds = 5;

        private RealTimeInfoWindow toastPopup;
        private UIElement mainRootElement;
        private DispatcherTimer closeTimer;
        private RealTimeInfoWindow savedFilesPopup;
        private RealTimeInfoWindow waitingOnPopup;
        private IReadOnlyList<string> pendingSavedFiles;
        private Action pendingOnDismissedByUser;
        private Action savedFilesOnDismissedByUser;

        /// <summary>
        /// Maximum number of file links shown in the saved-files toast.
        /// </summary>
        internal const int SavedFilesToastMaxLinks = 5;

        public ToastManager(UIElement rootElement)
        {
            mainRootElement = rootElement;
        }

        /// <summary>
        /// Display a notification to display on top right corner of canvas
        /// and display message passed as param
        /// </summary>
        /// <param name="content">The target content to display.</param>
        /// <param name="stayOpen">
        /// boolean indicates if the popup will stay open until user dismiss it
        /// note: all toasts are still auto-closed after a certain duration.</param>
        /// <param name="headerText">The header text to display.</param>
        /// <param name="hyperlinkText">The hyperlink text to display.</param>
        /// <param name="hyperlinkUri">The hyperlink uri to navigate to.</param>
        /// <param name="fileLinkUri">The file link uri to navigate to.</param>
        public void CreateRealTimeInfoWindow(
            string content,
            bool stayOpen = false,
            string headerText = "",
            string hyperlinkText = "",
            Uri hyperlinkUri = null,
            Uri fileLinkUri = null)
        {
            //Search a UIElement with the Name "statusBarPanel" inside the Dynamo VisualTree
            UIElement hostUIElement = GuideUtilities.FindChild(mainRootElement, "statusBarPanel");

            // When popup already exist, replace it
            CloseRealTimeInfoWindow();
            StopAutoCloseTimer();

            // Create the popup
            toastPopup = new RealTimeInfoWindow()
            {
                VerticalOffset = VerticalOffset,
                HorizontalOffset = HorizontalOffset,
                Placement = PlacementMode.Left,
                StaysOpen = stayOpen,
                HeaderContent = headerText,
                HyperlinkText = hyperlinkText,
                HyperlinkUri = hyperlinkUri,
                FileLinkUri = fileLinkUri
            };

            var showFileLink = !string.IsNullOrEmpty(fileLinkUri?.ToString());
            toastPopup.SetToastMessage(content, showFileLink, fileLinkUri);
            toastPopup.UpdateVisualState();

            if (hostUIElement != null)
                toastPopup.PlacementTarget = hostUIElement;
            toastPopup.IsOpen = true;
            StartAutoCloseTimer(AutoCloseSeconds);
        }

        /// <summary>
        /// Shows the toast that lists files saved by nodes, with a link to open each one.
        /// If that toast is already on screen, its list is updated in place, so repeated runs
        /// (for example in Automatic mode) do not make it flicker.
        /// Unlike other toasts, it is not closed automatically, and it never replaces another
        /// feature's toast: if one is on screen, it waits until that toast has closed.
        /// Other toasts may still replace it.
        /// </summary>
        /// <param name="files">Full paths of the files to list, newest first</param>
        /// <param name="onDismissedByUser">
        /// Called when the user closes the toast (close button, or the only link was clicked).
        /// Not called when the toast is replaced by another toast or by a newer list.</param>
        internal void ShowSavedFilesToast(IReadOnlyList<string> files, Action onDismissedByUser)
        {
            if (files == null || files.Count == 0) return;

            // Another feature's toast is on screen: wait for it to close before showing the saved files toast.
            // This relies on every other toast closing by itself: CreateRealTimeInfoWindow always starts the
            // auto-close timer, even for stayOpen toasts. A toast that never closed would hold this notice back
            // forever; the test WhenAnotherToastClosesByItselfThenSavedFilesToastAppears guards this.
            if (toastPopup != null && toastPopup.IsOpen && toastPopup != savedFilesPopup)
            {
                pendingSavedFiles = files;
                pendingOnDismissedByUser = onDismissedByUser;
                WaitForPopupToClose(toastPopup);
                return;
            }

            pendingSavedFiles = null;
            pendingOnDismissedByUser = null;
            savedFilesOnDismissedByUser = onDismissedByUser;

            if (savedFilesPopup != null && savedFilesPopup.IsOpen)
            {
                savedFilesPopup.SetSavedFilesMessage(Dynamo.Wpf.Properties.Resources.SavedFilesToastMessage, files, SavedFilesToastMaxLinks);
                savedFilesPopup.UpdateLocation();
                return;
            }

            CloseSavedFilesPopup();
            StopAutoCloseTimer();

            UIElement hostUIElement = GuideUtilities.FindChild(mainRootElement, "statusBarPanel");

            var popup = new RealTimeInfoWindow()
            {
                VerticalOffset = VerticalOffset,
                HorizontalOffset = HorizontalOffset,
                Placement = PlacementMode.Left,
                StaysOpen = true,
                HeaderContent = Dynamo.Wpf.Properties.Resources.SavedFilesToastHeader
            };
            popup.SetSavedFilesMessage(Dynamo.Wpf.Properties.Resources.SavedFilesToastMessage, files, SavedFilesToastMaxLinks);
            popup.UpdateVisualState();
            popup.DismissedByUser += () =>
            {
                if (savedFilesPopup == popup)
                {
                    savedFilesPopup = null;
                }
                savedFilesOnDismissedByUser?.Invoke();
            };

            if (hostUIElement != null)
                popup.PlacementTarget = hostUIElement;
            toastPopup = popup;
            savedFilesPopup = popup;
            popup.IsOpen = true;
        }

        /// <summary>
        /// Closes the saved-files toast, if it is open, and discards a list that is waiting to be shown.
        /// Other toasts are not affected.
        /// </summary>
        internal void CloseSavedFilesToast()
        {
            pendingSavedFiles = null;
            pendingOnDismissedByUser = null;
            savedFilesOnDismissedByUser = null;
            CloseSavedFilesPopup();
        }

        private void CloseSavedFilesPopup()
        {
            if (savedFilesPopup != null && savedFilesPopup.IsOpen)
            {
                savedFilesPopup.IsOpen = false;
            }
            savedFilesPopup = null;
        }

        private void WaitForPopupToClose(RealTimeInfoWindow popup)
        {
            if (waitingOnPopup == popup) return;

            if (waitingOnPopup != null)
            {
                waitingOnPopup.Closed -= WaitedPopup_Closed;
            }
            waitingOnPopup = popup;
            popup.Closed += WaitedPopup_Closed;
        }

        private void WaitedPopup_Closed(object sender, EventArgs e)
        {
            var popup = (RealTimeInfoWindow)sender;
            popup.Closed -= WaitedPopup_Closed;
            if (waitingOnPopup == popup)
            {
                waitingOnPopup = null;
            }

            // Let any code that is replacing this toast finish first, then check again.
            mainRootElement.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (pendingSavedFiles != null)
                {
                    ShowSavedFilesToast(pendingSavedFiles, pendingOnDismissedByUser);
                }
            }), DispatcherPriority.Background);
        }

        /// <summary>
        /// Closes the Popup if exist and it's open
        /// </summary>
        public void CloseRealTimeInfoWindow()
        {
            StopAutoCloseTimer();

            if (toastPopup != null && toastPopup.IsOpen)
            {
                toastPopup.IsOpen = false;
            }
        }
        /// <summary>
        /// This method will be used when the PlacementTarget element of the Popup was moved or resize so we need to update the popup
        /// </summary>
        internal void UpdateLocation()
        {
            if (toastPopup != null)
            {
                toastPopup.UpdateLocation();
            }
        }

        /// <summary>
        /// Returns if the Popup (Toast Notification) is open or not.
        /// </summary>
        internal bool PopupIsVisible
        {
            get
            {
                return toastPopup != null && toastPopup.IsOpen;
            }
        }

        /// <summary>
        /// The saved-files toast, or null when it is not shown. Exposed for tests.
        /// </summary>
        internal RealTimeInfoWindow SavedFilesPopup => savedFilesPopup;

        private void AutoCloseTimer_Tick(object sender, EventArgs e)
        {
            CloseRealTimeInfoWindow();
        }

        private void StartAutoCloseTimer(int seconds)
        {
            if (seconds <= 0) return;
            StopAutoCloseTimer();
            closeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            closeTimer.Tick += AutoCloseTimer_Tick;
            closeTimer.Start();
        }

        private void StopAutoCloseTimer()
        {
            if (closeTimer == null) return;
            closeTimer.Stop();
            closeTimer.Tick -= AutoCloseTimer_Tick;
            closeTimer = null;
        }
    }
}
