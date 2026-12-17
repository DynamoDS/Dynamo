using Dynamo.Wpf.UI.GuidedTour;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace Dynamo.Wpf.Views.GuidedTour
{
    /// <summary>
    /// Interaction logic for RealTimeInfoWindow.xaml
    /// </summary>
    public partial class RealTimeInfoWindow : Popup
    {
        private Hyperlink fileLink;
        private IReadOnlyList<string> savedFiles;
        private readonly List<Inline> statusInlines = new List<Inline>();

        /// <summary>
        /// Raised when the user closes the toast with the close button, or by clicking
        /// a link that closes it. Not raised when the toast is replaced by another toast.
        /// </summary>
        internal event Action DismissedByUser;

        /// <summary>
        /// This property contains the text that will be shown in the popup and it can be updated on runtime.
        /// </summary>
        public string TextContent { get; set; }

        /// <summary>
        /// This property contains the text that will be shown in the Hyperlink
        /// </summary>
        public string HyperlinkText { get; set; }

        /// <summary>
        /// This property contains the text that will be shown in the Header
        /// </summary>
        public string HeaderContent { get; set; }

        /// <summary>
        /// This property contains the URI that will be opened when the Hyperlink is clicked
        /// </summary>
        public Uri HyperlinkUri { get; set; }

        /// <summary>
        /// This property contains the path that will be opened when the file link is clicked
        /// </summary>
        public Uri FileLinkUri { get; set; }

        public RealTimeInfoWindow()
        {
            InitializeComponent();

            DataContext = this;
        }

        private void CleanRealTimeInfoWindow()
        {
            IsOpen = false;
        }

        /// <summary>
        /// This method is executed when the Close button in the RealTimeInfo window is pressed, so we clean the subscriptions to events
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void CloseButton_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            CleanRealTimeInfoWindow();
            DismissedByUser?.Invoke();
        }

        /// <summary>
        /// This method will update the current location of the RealTimeInfo window due that probably the window was moved or resized
        /// </summary>
        public void UpdateLocation()
        {
            if (IsOpen == true)
            {
                //This section will update the Popup location by calling the private method UpdatePosition using reflection
                var positionMethod = typeof(Popup).GetMethod("UpdatePosition", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                positionMethod.Invoke(this, null);
            }
        }
        private void TextBlock_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            BorderLine.Y2 = PopupGrid.ActualHeight /*+ ((TextBlock)sender).Margin.Bottom*/;
        }

        private void Hyperlink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            e.Handled = true;
        }

        internal void SetToastMessage(string sentencePrefix, bool showFileLink, Uri fileUri)
        {
            MessageTextBlock.Inlines.Clear();
            MessageTextBlock.Inlines.Add(new Run(sentencePrefix ?? string.Empty));

            if (showFileLink && fileUri != null)
            {
                if (fileLink != null)
                {
                    fileLink.RequestNavigate -= Hyperlink_RequestNavigate;
                }

                fileLink = new Hyperlink(new Run(Dynamo.Wpf.Properties.Resources.ToastHyperlinkPathText))
                {
                    NavigateUri = fileUri
                };

                var brush = TryFindResource("TextBlockLinkForegroundColor") as Brush;
                if (brush != null)
                {
                    fileLink.Foreground = brush;
                }

                fileLink.TextDecorations = null;

                fileLink.RequestNavigate += Hyperlink_RequestNavigate;

                MessageTextBlock.Inlines.Add(fileLink);
                MessageTextBlock.Inlines.Add(new Run("."));
            }
        }

        /// <summary>
        /// Fills the toast with a message and one link per saved file. Shows up to maxLinks
        /// file links, then "...and N more", and an "Open all" link when there is more than one file.
        /// Can be called again on an open toast to replace its list.
        /// </summary>
        /// <param name="message">Text shown above the links</param>
        /// <param name="files">Full paths of the saved files, newest first</param>
        /// <param name="maxLinks">Maximum number of file links to show</param>
        internal void SetSavedFilesMessage(string message, IReadOnlyList<string> files, int maxLinks)
        {
            savedFiles = files;
            statusInlines.Clear();

            MessageTextBlock.Inlines.Clear();
            MessageTextBlock.Inlines.Add(new Run(message ?? string.Empty));

            var closeAfterOpening = files.Count == 1;
            foreach (var file in files.Take(maxLinks))
            {
                MessageTextBlock.Inlines.Add(new LineBreak());
                MessageTextBlock.Inlines.Add(CreateLink(Path.GetFileName(file), file, () => OpenSavedFile(file, closeAfterOpening)));
            }

            if (files.Count > maxLinks)
            {
                MessageTextBlock.Inlines.Add(new LineBreak());
                MessageTextBlock.Inlines.Add(new Run(string.Format(Dynamo.Wpf.Properties.Resources.SavedFilesToastMoreFiles, files.Count - maxLinks)));
            }

            if (files.Count > 1)
            {
                MessageTextBlock.Inlines.Add(new LineBreak());
                MessageTextBlock.Inlines.Add(CreateLink(Dynamo.Wpf.Properties.Resources.SavedFilesToastOpenAll, null, OpenAllSavedFiles));
            }
        }

        private Hyperlink CreateLink(string text, string toolTip, Action onClick)
        {
            var link = new Hyperlink(new Run(text))
            {
                TextDecorations = null,
                ToolTip = toolTip
            };

            if (TryFindResource("TextBlockLinkForegroundColor") is Brush brush)
            {
                link.Foreground = brush;
            }

            link.Click += (sender, e) => onClick();
            return link;
        }

        private void OpenSavedFile(string filePath, bool closeAfterOpening)
        {
            var opened = TryOpenFile(filePath, out var failure);
            ShowStatus(opened ? Array.Empty<string>() : new[] { failure });

            if (opened && closeAfterOpening)
            {
                CleanRealTimeInfoWindow();
                DismissedByUser?.Invoke();
            }
        }

        private void OpenAllSavedFiles()
        {
            var failures = new List<string>();
            foreach (var file in savedFiles)
            {
                if (!TryOpenFile(file, out var failure))
                {
                    failures.Add(failure);
                }
            }

            ShowStatus(failures);

            if (failures.Count == 0)
            {
                CleanRealTimeInfoWindow();
                DismissedByUser?.Invoke();
            }
        }

        private static bool TryOpenFile(string filePath, out string failure)
        {
            failure = null;

            if (!File.Exists(filePath))
            {
                failure = string.Format(Dynamo.Wpf.Properties.Resources.SavedFilesToastFileNotFound, Path.GetFileName(filePath));
                return false;
            }

            try
            {
                Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true })?.Dispose();
                return true;
            }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException || ex is IOException)
            {
                // For example: no program is associated with this file type.
                failure = string.Format(Dynamo.Wpf.Properties.Resources.SavedFilesToastFileCouldNotOpen, Path.GetFileName(filePath));
                return false;
            }
        }

        private void ShowStatus(IReadOnlyCollection<string> messages)
        {
            foreach (var inline in statusInlines)
            {
                MessageTextBlock.Inlines.Remove(inline);
            }
            statusInlines.Clear();

            foreach (var message in messages)
            {
                var lineBreak = new LineBreak();
                var run = new Run(message) { FontStyle = FontStyles.Italic };
                MessageTextBlock.Inlines.Add(lineBreak);
                MessageTextBlock.Inlines.Add(run);
                statusInlines.Add(lineBreak);
                statusInlines.Add(run);
            }
        }

        internal void UpdateVisualState()
        {
            HeaderTextBlock.Visibility =
                string.IsNullOrWhiteSpace(HeaderContent)
                ? Visibility.Collapsed
                : Visibility.Visible;

            HyperlinkTextBlock.Visibility =
                string.IsNullOrWhiteSpace(HyperlinkText)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
    }
}
