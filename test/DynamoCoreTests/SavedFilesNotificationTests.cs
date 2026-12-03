using System;
using System.Collections.Generic;
using Dynamo.Models;
using DynamoServices;
using NUnit.Framework;

namespace Dynamo.Tests
{
    /// <summary>
    /// Tests for collecting files that nodes report as saved during a graph run,
    /// and announcing them once the run has finished (DYN-9106).
    /// </summary>
    [TestFixture]
    class SavedFilesNotificationTests : DynamoModelTestBase
    {
        private const string FirstFile = @"C:\Output\first.xlsx";
        private const string SecondFile = @"C:\Output\second.xlsx";

        [SetUp]
        public void ClearSavedFiles()
        {
            CurrentDynamoModel.TakeSavedFilesFromCurrentRun();
        }

        [Test]
        [Category("UnitTests")]
        public void WhenNodesReportSavedFilesThenTheyAreCollectedInReportOrder()
        {
            // Arrange
            FileSavedEvents.OnFileSaved(FirstFile);
            FileSavedEvents.OnFileSaved(SecondFile);

            // Act
            var files = CurrentDynamoModel.TakeSavedFilesFromCurrentRun();

            // Assert
            CollectionAssert.AreEqual(new[] { FirstFile, SecondFile }, files);
        }

        [Test]
        [Category("UnitTests")]
        public void WhenSavedFilesAreTakenThenTheListIsEmptiedForTheNextRun()
        {
            // Arrange
            FileSavedEvents.OnFileSaved(FirstFile);
            CurrentDynamoModel.TakeSavedFilesFromCurrentRun();

            // Act
            var files = CurrentDynamoModel.TakeSavedFilesFromCurrentRun();

            // Assert
            Assert.AreEqual(0, files.Count);
        }

        [Test]
        [Category("UnitTests")]
        public void WhenAnEmptyPathIsReportedThenItIsIgnored()
        {
            // Arrange
            FileSavedEvents.OnFileSaved(string.Empty);
            FileSavedEvents.OnFileSaved(null);

            // Act
            var files = CurrentDynamoModel.TakeSavedFilesFromCurrentRun();

            // Assert
            Assert.AreEqual(0, files.Count);
        }

        [Test]
        [Category("UnitTests")]
        public void WhenEvaluationCompletesThenSavedFilesAreAnnouncedOnce()
        {
            // Arrange
            var notifications = new List<IReadOnlyList<string>>();
            Action<IReadOnlyList<string>> onNotification = files => notifications.Add(files);
            FileSavedEvents.OnFileSaved(FirstFile);
            FileSavedEvents.OnFileSaved(SecondFile);
            CurrentDynamoModel.RequestSavedFilesNotification += onNotification;

            // Act
            try
            {
                CurrentDynamoModel.OnEvaluationCompleted(this, new EvaluationCompletedEventArgs(true));
            }
            finally
            {
                CurrentDynamoModel.RequestSavedFilesNotification -= onNotification;
            }

            // Assert
            Assert.AreEqual(1, notifications.Count);
            CollectionAssert.AreEqual(new[] { FirstFile, SecondFile }, notifications[0]);
        }

        [Test]
        [Category("UnitTests")]
        public void WhenEvaluationFailsThenSavedFilesAreStillAnnounced()
        {
            // Arrange - files saved before the failure were really saved
            var notifications = new List<IReadOnlyList<string>>();
            Action<IReadOnlyList<string>> onNotification = files => notifications.Add(files);
            FileSavedEvents.OnFileSaved(FirstFile);
            CurrentDynamoModel.RequestSavedFilesNotification += onNotification;

            // Act
            try
            {
                CurrentDynamoModel.OnEvaluationCompleted(this,
                    new EvaluationCompletedEventArgs(true, new InvalidOperationException("Simulated engine failure")));
            }
            finally
            {
                CurrentDynamoModel.RequestSavedFilesNotification -= onNotification;
            }

            // Assert
            Assert.AreEqual(1, notifications.Count);
            CollectionAssert.AreEqual(new[] { FirstFile }, notifications[0]);
        }

        [Test]
        [Category("UnitTests")]
        public void WhenEvaluationCompletesWithoutSavedFilesThenNothingIsAnnounced()
        {
            // Arrange
            var notificationCount = 0;
            Action<IReadOnlyList<string>> onNotification = files => notificationCount++;
            CurrentDynamoModel.RequestSavedFilesNotification += onNotification;

            // Act
            try
            {
                CurrentDynamoModel.OnEvaluationCompleted(this, new EvaluationCompletedEventArgs(true));
            }
            finally
            {
                CurrentDynamoModel.RequestSavedFilesNotification -= onNotification;
            }

            // Assert
            Assert.AreEqual(0, notificationCount);
        }

        [Test]
        [Category("UnitTests")]
        public void WhenEvaluationCompletesThenFilesDoNotCarryOverToTheNextRun()
        {
            // Arrange
            FileSavedEvents.OnFileSaved(FirstFile);
            CurrentDynamoModel.OnEvaluationCompleted(this, new EvaluationCompletedEventArgs(true));

            // Act
            var files = CurrentDynamoModel.TakeSavedFilesFromCurrentRun();

            // Assert
            Assert.AreEqual(0, files.Count);
        }
    }
}
