using System;

namespace DynamoServices
{
    public class LogWarningMessageEventArgs : EventArgs
    {
        public string message { get; internal set; }
        public Version IntroducedInVersion { get; internal set; }

        public LogWarningMessageEventArgs(string msg)
        {
            message = msg;
        }

        public LogWarningMessageEventArgs(string msg, Version introducedInVersion)
            : this(msg)
        {
            IntroducedInVersion = introducedInVersion;
        }
    }

    public delegate void LogWarningMessageEventHandler(LogWarningMessageEventArgs args);

    public static class LogWarningMessageEvents
    {
        /// <summary>
        /// event handler for logging info message
        /// </summary>
        internal static event LogWarningMessageEventHandler LogInfoMessage;

        /// <summary>
        /// event handler for logging warning message
        /// </summary>
        public static event LogWarningMessageEventHandler LogWarningMessage;

        /// <summary>
        /// Log node warning message
        /// </summary>
        /// <param name="message">warning message</param>
        public static void OnLogWarningMessage(string message)
        {
            if (LogWarningMessage != null)
                LogWarningMessage?.Invoke(new LogWarningMessageEventArgs(message));
        }

        /// <summary>
        /// Log node info message
        /// </summary>
        /// <param name="message">info message</param>
        public static void OnLogInfoMessage(string message)
        {
            LogInfoMessage?.Invoke(new LogWarningMessageEventArgs(message));
        }

        /// <summary>
        /// Log node info message with the Dynamo version it was introduced in.
        /// Info messages with a version will only be displayed if the workspace was created
        /// in a Dynamo version older than the specified introducedInVersion.
        /// For new unsaved workspaces, versioned messages are always suppressed.
        /// </summary>
        /// <param name="message">info message</param>
        /// <param name="introducedInVersion">Dynamo version the message was introduced in</param>
        public static void OnLogInfoMessage(string message, Version introducedInVersion)
        {
            LogInfoMessage?.Invoke(new LogWarningMessageEventArgs(message, introducedInVersion));
        }
    }

    internal static class LoadLibraryEvents
    {
        /// <summary>
        /// Raised when loading of a library fails. A failure message is passed as a parameter.
        /// </summary>
        internal static event Action<string, string> LoadLibraryFailure;

        internal static void OnLoadLibraryFailure(string failureMessage, string messageBoxTitle)
        {
            LoadLibraryFailure?.Invoke(failureMessage, messageBoxTitle);
        }
    }
    /// <summary>
    /// Used to log to the dynamo console from places where we do not have a reference
    /// to the Dynamo console.
    /// </summary>
    internal static class DynamoConsoleLogger
    {
        public static event Action<string> LogMessageToDynamoConsole;

        public static event Action<string> LogErrorToDynamoConsole;

        public static void OnLogMessageToDynamoConsole(string message)
        {
            LogMessageToDynamoConsole?.Invoke(message);
        }

        public static void OnLogErrorToDynamoConsole(string message)
        {
            LogErrorToDynamoConsole?.Invoke(message);
        }
    }

    /// <summary>
    /// Lets nodes report files they have saved, so Dynamo can offer links to open them once
    /// the graph run has finished.
    /// </summary>
    internal static class FileSavedEvents
    {
        /// <summary>
        /// Raised when a node has saved a file.
        /// </summary>
        internal static event Action<string> FileSaved;

        /// <summary>
        /// Reports a saved file. Does nothing when no one is listening.
        /// </summary>
        /// <param name="filePath">Full path for the saved file</param>
        internal static void OnFileSaved(string filePath)
        {
            FileSaved?.Invoke(filePath);
        }
    }
}
