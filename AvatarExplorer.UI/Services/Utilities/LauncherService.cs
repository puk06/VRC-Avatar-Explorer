using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using AvatarExplorer.Core.Services.System;
using AvatarExplorer.Core.Utils;
using AvatarExplorer.UI.Services.System;
using ErrorOr;

namespace AvatarExplorer.UI.Services.Utilities;

internal static class LauncherService
{
    private static ILauncher? GetLauncher(TopLevel? topLevel) => topLevel?.Launcher;

    internal static async Task<ErrorOr<Success>> OpenFile(string filePath)
    {
        if (PathUtils.IsUnitypackageFile(filePath))
        {
            var settings = InstanceRepository.RuntimeSettings;
            if (settings.UseCustomUnitypackageCommand && !string.IsNullOrWhiteSpace(settings.CustomUnitypackageCommand))
            {
                return RunCommand(settings.CustomUnitypackageCommand, filePath);
            }
        }

        try
        {
            var launcher = GetLauncher(TopLevelProvider.Current);
            if (launcher == null) return Error.Failure(description: "Failed to get launcher.");

            var fileInfo = new FileInfo(filePath);
            await launcher.LaunchFileInfoAsync(fileInfo);

            return Result.Success;
        }
        catch (Exception ex)
        {
            ErrorManager.Instance.PostInternalError($"Failed to open file: '{filePath}'.", ex);
            return Error.Failure(description: "Failed to open file.");
        }
    }

    internal static async Task<ErrorOr<Success>> OpenFolder(string folderPath)
    {
        try
        {
            var launcher = GetLauncher(TopLevelProvider.Current);
            if (launcher == null) return Error.Failure(description: "Failed to get launcher.");

            var folderInfo = new DirectoryInfo(folderPath);
            await launcher.LaunchDirectoryInfoAsync(folderInfo);

            return Result.Success;
        }
        catch (Exception ex)
        {
            ErrorManager.Instance.PostError($"Failed to open directory: '{folderPath}'.", ex);
            return Error.Failure(description: "Failed to open directory.");
        }
    }

    internal static ErrorOr<Success> RunCommand(string commandLine, string filePath)
    {
        try
        {
            var (fileName, argumentTemplate) = SplitCommandLine(commandLine);
            if (string.IsNullOrEmpty(fileName)) return Error.Failure(description: "Command is empty.");

            var quotedPath = QuoteArgument(filePath);
            var hasPlaceholder = argumentTemplate.Contains("{path}");
            var arguments = argumentTemplate
                .Replace($"\"{{path}}\"", quotedPath)
                .Replace("{path}", quotedPath);

            if (!hasPlaceholder)
            {
                arguments = string.IsNullOrEmpty(arguments) ? quotedPath : $"{arguments} {quotedPath}";
            }

            var processStartInfo = new ProcessStartInfo(fileName)
            {
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            Process.Start(processStartInfo);
            return Result.Success;
        }
        catch (Exception ex)
        {
            ErrorManager.Instance.PostInternalError($"Failed to execute command: '{commandLine}' for '{filePath}'.", ex);
            return Error.Failure(description: "Failed to execute command.");
        }
    }

    private static (string FileName, string Arguments) SplitCommandLine(string commandLine)
    {
        commandLine = commandLine.Trim();
        if (commandLine.Length == 0) return (string.Empty, string.Empty);

        if (commandLine[0] == '"')
        {
            int closingQuoteIndex = commandLine.IndexOf('"', 1);
            if (closingQuoteIndex < 0) return (commandLine[1..], string.Empty);
            return (commandLine[1..closingQuoteIndex], commandLine[(closingQuoteIndex + 1)..].TrimStart());
        }

        int separatorIndex = commandLine.IndexOfAny([' ', '\t']);
        if (separatorIndex < 0) return (commandLine, string.Empty);
        return (commandLine[..separatorIndex], commandLine[(separatorIndex + 1)..].TrimStart());
    }

    private static string QuoteArgument(string value)
    {
        if (!value.Any(char.IsWhiteSpace) && !value.Contains('"')) return value;
        return $"\"{value.Replace("\"", "\\\"")}\"";
    }

    internal static async Task<ErrorOr<Success>> OpenUri(string uri)
    {
        try
        {
            var launcher = GetLauncher(TopLevelProvider.Current);
            if (launcher == null) return Error.Failure(description: "Failed to get launcher.");

            var uriInfo = new Uri(uri);
            await launcher.LaunchUriAsync(uriInfo);

            return Result.Success;
        }
        catch (Exception ex)
        {
            ErrorManager.Instance.PostError($"Failed to open Uri: '{uri}'.", ex);
            return Error.Failure(description: "Failed to open uri.");
        }
    }
}
