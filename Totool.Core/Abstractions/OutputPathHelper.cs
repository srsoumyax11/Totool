using System.IO;

namespace Totool.Core.Abstractions;

public static class OutputPathHelper
{
    /// <summary>
    /// Returns <paramref name="candidatePath"/> if it does not exist; otherwise appends
    /// <c>_2</c>, <c>_3</c>, ... before the extension until a non-existing path is found.
    /// </summary>
    public static string GetUniqueFilePath(string candidatePath)
    {
        if (!File.Exists(candidatePath))
        {
            return candidatePath;
        }

        var dir = Path.GetDirectoryName(candidatePath) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(candidatePath);
        var ext = Path.GetExtension(candidatePath);

        var index = 2;
        while (true)
        {
            var next = Path.Combine(dir, $"{stem}_{index}{ext}");
            if (!File.Exists(next))
            {
                return next;
            }
            index++;
        }
    }

    /// <summary>
    /// Returns <paramref name="candidateDirectory"/> if it does not exist; otherwise appends
    /// <c>_2</c>, <c>_3</c>, ... until a non-existing directory path is found.
    /// </summary>
    public static string GetUniqueDirectoryPath(string candidateDirectory)
    {
        if (!Directory.Exists(candidateDirectory))
        {
            return candidateDirectory;
        }

        var parent = Path.GetDirectoryName(candidateDirectory) ?? string.Empty;
        var name = Path.GetFileName(candidateDirectory);

        var index = 2;
        while (true)
        {
            var next = Path.Combine(parent, $"{name}_{index}");
            if (!Directory.Exists(next))
            {
                return next;
            }
            index++;
        }
    }

    /// <summary>
    /// Returns <c>parentDirectory\folderName</c> if it does not exist; otherwise appends
    /// <c> (1)</c>, <c> (2)</c>, ... until a non-existing directory path is found.
    /// </summary>
    public static string GetIncrementedDirectoryPath(string parentDirectory, string folderName)
    {
        var basePath = Path.Combine(parentDirectory, folderName);
        if (!Directory.Exists(basePath))
        {
            return basePath;
        }

        var index = 1;
        while (true)
        {
            var next = Path.Combine(parentDirectory, $"{folderName} ({index})");
            if (!Directory.Exists(next))
            {
                return next;
            }
            index++;
        }
    }
}
