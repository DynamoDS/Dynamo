using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Dynamo.ViewModels;

namespace Dynamo.UI.Controls
{
    /// <summary>
    /// Canvas chip summarizing the latest Autodesk Assistant turn.
    /// </summary>
    internal partial class AIChangeSummaryChip : UserControl
    {
        public AIChangeSummaryChip()
        {
            InitializeComponent();
        }

        /// <summary>"Previous change".</summary>
        internal Button PreviousButton => previousButton;

        /// <summary>The step count, such as "– of 1".</summary>
        internal Button StepButton => stepButton;

        /// <summary>"Next change".</summary>
        internal Button NextButton => nextButton;

        /// <summary>"Undo all".</summary>
        internal Button UndoAllButton => undoAllButton;

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            chip.DataContext = (e.NewValue as WorkspaceViewModel)?.AIChangeSummaryChip;
        }

        private void OnMouseButton(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
        }

        private void OnChipButtonGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is not Button button || !ReferenceEquals(e.OriginalSource, button))
            {
                return;
            }

            // Narrator does not read a button name when focus moves inside the graph.
            // One notification is what it speaks.
            var peer = UIElementAutomationPeer.FromElement(button)
                ?? UIElementAutomationPeer.CreatePeerForElement(button);
            peer?.RaiseNotificationEvent(
                AutomationNotificationKind.Other,
                AutomationNotificationProcessing.ImportantMostRecent,
                AutomationProperties.GetName(button),
                "AIChangeSummaryChip");
        }
    }
}
