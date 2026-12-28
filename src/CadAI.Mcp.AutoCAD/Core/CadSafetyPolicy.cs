#nullable disable
using System;
using System.Collections.Generic;
using System.IO;

namespace CadAI.Mcp.AutoCAD.Core
{
    /// <summary>Pure validation shared by the native command and local file gateways.</summary>
    internal static class CadSafetyPolicy
    {
        // These commands are interactive native fallback operations; available
        // structured cad_* tools remain preferred for automated modification.
        private static readonly HashSet<string> NativeCommands = new HashSet<string>(
            new[] { "FILLET", "CHAMFER", "HATCH", "MATCHPROP", "QSELECT", "OVERKILL" },
            StringComparer.OrdinalIgnoreCase);

        public static string ValidateNativeCommand(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return "A native command name is required.";
            foreach (char ch in command)
                if (char.IsControl(ch)) return "Control characters and command chains are prohibited.";
            string token = command.Trim();
            if (token.StartsWith("._", StringComparison.Ordinal) || token.StartsWith("_.", StringComparison.Ordinal))
                token = token.Substring(2);
            else if (token.StartsWith("_", StringComparison.Ordinal) || token.StartsWith(".", StringComparison.Ordinal))
                token = token.Substring(1);
            if (!NativeCommands.Contains(token))
                return "Native fallback accepts only FILLET, CHAMFER, HATCH, MATCHPROP, QSELECT, or OVERKILL, without arguments. Use dedicated cad_* tools or ask the user to run an unsupported command manually.";
            return null;
        }

        public static bool IsWithinRoots(string candidate, IEnumerable<string> roots)
        {
            try
            {
                if (!Path.IsPathRooted(candidate) || roots == null) return false;
                string full = Path.GetFullPath(candidate);
                foreach (string root in roots)
                {
                    if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) continue;
                    string normalized = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        + Path.DirectorySeparatorChar;
                    string comparison = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        + Path.DirectorySeparatorChar;
                    if (comparison.StartsWith(normalized, StringComparison.OrdinalIgnoreCase) && NoReparsePoints(full))
                        return true;
                }
            }
            catch { }
            return false;
        }

        // Reject Windows junctions/reparse points in every existing component,
        // including the target file itself. This is a containment check, not a
        // guarantee against a malicious concurrent filesystem process.
        private static bool NoReparsePoints(string path)
        {
            for (string current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            {
                try
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
            return true;
        }

        public static string ValidateOutputPath(ref string path, string extension, bool overwrite)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) return "An output path is required.";
                foreach (char ch in path)
                    if (char.IsControl(ch) || ch == '"' || ch == ';')
                        return "Invalid output path character.";
                path = Path.GetFullPath(path);
                if (!string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
                    return "Expected an output file with extension " + extension + ".";
                if (!NoReparsePoints(path)) return "Output path contains a symbolic link or junction.";
                if (Directory.Exists(path)) return "Output target is a directory.";
                if (File.Exists(path) && !overwrite)
                    return "Output already exists. Use a new name or explicitly set overwrite=true after approval: " + path;
                return null;
            }
            catch (Exception ex) { return "Invalid output path: " + ex.Message; }
        }
    }
}
