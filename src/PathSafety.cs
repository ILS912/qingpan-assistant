using System;
using System.IO;
using System.Security;

namespace QingPan
{
    /// <summary>
    /// Deleting files is deliberately restricted to C: and D:, and the path is checked
    /// again immediately before deletion. No directory is ever removed recursively.
    /// </summary>
    public static class PathSafety
    {
        public static bool IsAllowedDriveRoot(string root)
        {
            if (string.IsNullOrEmpty(root) || root.Length != 3) return false;
            char drive = char.ToUpperInvariant(root[0]);
            return (drive == 'C' || drive == 'D') && root[1] == ':' && root[2] == '\\';
        }

        public static bool IsOnAllowedDrive(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return false;
            try
            {
                string normalized = Path.GetFullPath(fullPath);
                return IsAllowedDriveRoot(Path.GetPathRoot(normalized));
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Validates a concrete file for deletion. The full path must resolve to C: or D:,
        /// no component may be a reparse point, and the final path must not be a directory.
        /// </summary>
        public static bool TryValidateCleanupFile(string path, out string fullPath, out string error, out bool missing)
        {
            fullPath = null;
            error = null;
            missing = false;

            if (string.IsNullOrWhiteSpace(path))
            {
                error = "路径为空。";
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

            if (fullPath.StartsWith("\\\\", StringComparison.Ordinal) || fullPath.StartsWith("//", StringComparison.Ordinal))
            {
                error = "只能删除本机 C 盘或 D 盘中的文件，网络路径已拒绝。";
                fullPath = null;
                return false;
            }

            string root = Path.GetPathRoot(fullPath);
            if (!IsAllowedDriveRoot(root))
            {
                error = "只能删除本机 C 盘或 D 盘中的文件。";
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

        public static bool IsSafeCleanupFile(string path, out string error)
        {
            string fullPath;
            bool missing;
            bool ok = TryValidateCleanupFile(path, out fullPath, out error, out missing);
            return ok;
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
    }
}
