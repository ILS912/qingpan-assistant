using System;
using System.Collections.Generic;
using System.IO;
using System.Security;

namespace QingPan
{
    /// <summary>
    /// Files are only deleted from the drive chosen for this scan. The checks below
    /// run again immediately before deletion. No directory is ever removed recursively.
    /// </summary>
    public static class PathSafety
    {
        /// <summary>
        /// True for a ready, locally attached disk root (fixed, removable or RAM disk).
        /// It never accepts a network share or an optical drive.
        /// </summary>
        public static bool IsAllowedDriveRoot(string root)
        {
            if (string.IsNullOrEmpty(root) || root.Length != 3) return false;
            char drive = char.ToUpperInvariant(root[0]);
            if (drive < 'A' || drive > 'Z' || root[1] != ':' || root[2] != '\\') return false;
            try
            {
                DriveInfo info = new DriveInfo(root.Substring(0, 2));
                return info.IsReady && DriveCatalog.IsSelectableDriveType(info.DriveType);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Legacy boundary check: the path must be on any ready local disk.
        /// MainForm and DeletionService additionally narrow this to the chosen disk.
        /// </summary>
        public static bool IsOnAllowedDrive(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return false;
            try
            {
                string normalized = Path.GetFullPath(fullPath);
                if (IsUncPath(normalized)) return false;
                string root = Path.GetPathRoot(normalized);
                return IsAllowedDriveRoot(root);
            }
            catch
            {
                return false;
            }
        }

        public static bool IsOnAllowedDrive(string fullPath, IEnumerable<string> allowedRoots)
        {
            return IsWithinAnyRoot(fullPath, allowedRoots);
        }

        /// <summary>
        /// True when the full path is inside one of the roots explicitly selected for
        /// this operation. A real drive root is validated as a ready local disk. A
        /// directory root is used only by the guarded sandbox test mode.
        /// </summary>
        public static bool IsWithinAnyRoot(string path, IEnumerable<string> allowedRoots)
        {
            if (string.IsNullOrEmpty(path) || allowedRoots == null) return false;
            string full;
            try { full = Path.GetFullPath(path); }
            catch { return false; }
            if (IsUncPath(full)) return false;

            foreach (string candidate in allowedRoots)
            {
                string root = NormalizeAllowedRoot(candidate);
                if (root == null) continue;
                if (IsUnderRoot(full, root)) return true;
            }
            return false;
        }

        /// <summary>
        /// Validates a concrete file for deletion against the current disk boundary.
        /// The caller must supply the chosen root(s); an empty/missing scope fails closed.
        /// The path must be inside that root, no component may be a reparse point, and
        /// the final path must not be a directory.
        /// </summary>
        public static bool TryValidateCleanupFile(string path, IEnumerable<string> allowedRoots,
            out string fullPath, out string error, out bool missing)
        {
            fullPath = null;
            error = null;
            missing = false;

            if (string.IsNullOrWhiteSpace(path))
            {
                error = "路径为空。";
                return false;
            }
            if (allowedRoots == null)
            {
                error = "未指定本次所选的磁盘，已拒绝删除。";
                return false;
            }

            try
            {
                fullPath = Path.GetFullPath(path);
            }
            catch (Exception ex)
            {
                error = "路径格式无效：" + ex.Message;
                return false;
            }

            if (IsUncPath(fullPath))
            {
                error = "只能删除本机磁盘中的文件，网络路径已拒绝。";
                fullPath = null;
                return false;
            }

            if (!IsWithinAnyRoot(fullPath, allowedRoots))
            {
                error = "只能删除本次所选磁盘中的文件，其他位置已拒绝。";
                fullPath = null;
                return false;
            }

            string root = Path.GetPathRoot(fullPath);
            if (string.IsNullOrEmpty(root))
            {
                error = "无法确定文件所在磁盘。";
                fullPath = null;
                return false;
            }

            if (fullPath.IndexOf(':', 2) >= 0)
            {
                error = "路径中含有不允许的冒号。";
                return false;
            }

            if (fullPath.Length <= root.Length)
            {
                error = "不能删除磁盘根目录。";
                return false;
            }

            string remainder = fullPath.Substring(root.Length);
            string[] parts = remainder.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                error = "不能删除磁盘根目录。";
                return false;
            }

            string current = root;
            try
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    current = Path.Combine(current, parts[i]);
                    bool isLast = (i == parts.Length - 1);

                    FileAttributes attributes;
                    try
                    {
                        attributes = File.GetAttributes(current);
                    }
                    catch (FileNotFoundException)
                    {
                        missing = true;
                        error = "文件已不存在。";
                        return false;
                    }
                    catch (DirectoryNotFoundException)
                    {
                        missing = true;
                        error = "文件所在目录已不存在。";
                        return false;
                    }

                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        error = "路径包含符号链接或目录联接，已拒绝删除。";
                        return false;
                    }

                    if (!isLast && (attributes & FileAttributes.Directory) == 0)
                    {
                        error = "路径的上级位置不是文件夹，已拒绝删除。";
                        return false;
                    }

                    if (isLast && (attributes & FileAttributes.Directory) != 0)
                    {
                        error = "只能删除文件，启动器不会删除文件夹。";
                        return false;
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                error = "没有权限检查该路径。";
                return false;
            }
            catch (SecurityException)
            {
                error = "没有权限检查该路径。";
                return false;
            }
            catch (IOException ex)
            {
                error = "检查路径时出错：" + ex.Message;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Used by the scanner before it starts walking a configured root. Child reparse
        /// points are skipped by the directory walker itself.
        /// </summary>
        public static bool HasReparsePointInChain(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                string fullPath = Path.GetFullPath(path);
                string root = Path.GetPathRoot(fullPath);
                if (string.IsNullOrEmpty(root)) return false;
                string remainder = fullPath.Substring(root.Length);
                string[] parts = remainder.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                string current = root;
                for (int i = 0; i < parts.Length; i++)
                {
                    current = Path.Combine(current, parts[i]);
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(current); }
                    catch (FileNotFoundException) { return false; }
                    catch (DirectoryNotFoundException) { return false; }
                    if ((attributes & FileAttributes.ReparsePoint) != 0) return true;
                }
            }
            catch
            {
                return true;
            }
            return false;
        }

        private static bool IsUncPath(string fullPath)
        {
            return fullPath.StartsWith("\\\\", StringComparison.Ordinal)
                || fullPath.StartsWith("//", StringComparison.Ordinal);
        }

        private static string NormalizeAllowedRoot(string root)
        {
            if (string.IsNullOrWhiteSpace(root)) return null;
            try
            {
                if (!Path.IsPathRooted(root)) return null;
                string full = Path.GetFullPath(root);
                if (IsUncPath(full)) return null;
                string pathRoot = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(pathRoot)) return null;
                if (string.Equals(full, pathRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return IsAllowedDriveRoot(pathRoot) ? pathRoot : null;
                }
                full = full.TrimEnd('\\');
                if (full.Length <= pathRoot.Length) return null;
                return full;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsUnderRoot(string fullPath, string normalizedRoot)
        {
            if (string.Equals(fullPath, normalizedRoot, StringComparison.OrdinalIgnoreCase)) return true;
            string prefix = normalizedRoot.EndsWith("\\", StringComparison.Ordinal)
                ? normalizedRoot
                : normalizedRoot + "\\";
            return fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
    }
}
