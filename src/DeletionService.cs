using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace QingPan
{
    public enum DeleteResultStatus
    {
        Recycled,
        PermanentlyDeleted,
        AlreadyMissing,
        ChangedSinceScan,
        BlockedBySafetyCheck,
        Failed,
        NotProcessed
    }

    public sealed class DeleteFileResult
    {
        public string Path { get; set; }
        public DeleteResultStatus Status { get; set; }
        public string Message { get; set; }
        public long Size { get; set; }

        public bool FileWasRemoved
        {
            get
            {
                return Status == DeleteResultStatus.Recycled
                    || Status == DeleteResultStatus.PermanentlyDeleted;
            }
        }

        public bool RemovedFromList
        {
            get
            {
                return FileWasRemoved || Status == DeleteResultStatus.AlreadyMissing;
            }
        }
    }

    public sealed class DeleteProgress
    {
        public int Completed { get; set; }
        public int Total { get; set; }
        public string CurrentPath { get; set; }
    }

    public sealed class DeleteOutcome
    {
        public DeleteMode Mode { get; set; }
        public List<DeleteFileResult> Results { get; set; }
        public string LogPath { get; set; }
        public string LogError { get; set; }
        public DateTime StartedLocal { get; set; }
        public TimeSpan Duration { get; set; }
        public bool Cancelled { get; set; }

        public DeleteOutcome()
        {
            Results = new List<DeleteFileResult>();
        }
    }

    /// <summary>
    /// Performs only the user-confirmed deletion. Every path is revalidated immediately
    /// before it is touched. Files only: there is no recursive directory deletion here.
    /// </summary>
    public sealed class DeletionService
    {
        public static DeleteOutcome Delete(IList<SuggestionItem> items, DeleteMode mode, string appDataDir,
            IEnumerable<string> allowedRoots, string expectedVolumeIdentity,
            Action<DeleteProgress> report, CancellationToken cancellationToken)
        {
            DeleteOutcome outcome = new DeleteOutcome();
            outcome.Mode = mode;
            outcome.StartedLocal = DateTime.Now;
            Stopwatch watch = Stopwatch.StartNew();
            if (items == null) items = new List<SuggestionItem>();

            StreamWriter writer = null;
            try
            {
                if (!string.IsNullOrEmpty(appDataDir))
                {
                    string logDir = Path.Combine(appDataDir, "logs");
                    Directory.CreateDirectory(logDir);
                    string logPath = Path.Combine(logDir, "cleanup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".log");
                    writer = new StreamWriter(logPath, false, new UTF8Encoding(false));
                    outcome.LogPath = logPath;
                    writer.WriteLine("清盘助手 · 清理操作记录");
                    writer.WriteLine("开始时间：" + outcome.StartedLocal.ToString("yyyy-MM-dd HH:mm:ss"));
                    writer.WriteLine("删除方式：" + (mode == DeleteMode.Recycle ? "移到回收站" : "永久删除"));
                    writer.WriteLine("说明：只处理用户在界面中勾选并再次确认的文件。");
                    writer.WriteLine("------------------------------------------------------------");
                }
            }
            catch (Exception ex)
            {
                outcome.LogError = "无法创建操作日志：" + ex.Message;
                if (writer != null)
                {
                    try { writer.Dispose(); } catch { }
                    writer = null;
                    outcome.LogPath = null;
                }
            }

            try
            {
                for (int i = 0; i < items.Count; i++)
                {
                    SuggestionItem item = items[i];
                    DeleteFileResult result;

                    if (cancellationToken.IsCancellationRequested)
                    {
                        outcome.Cancelled = true;
                        result = new DeleteFileResult();
                        result.Path = item.Path;
                        result.Status = DeleteResultStatus.NotProcessed;
                        result.Message = "操作已取消，未处理。";
                        result.Size = item.Size;
                    }
                    else
                    {
                        result = DeleteOne(item, mode, allowedRoots, expectedVolumeIdentity);
                    }
                    outcome.Results.Add(result);
                    WriteLogLine(writer, result, ref outcome);
                    if (report != null)
                    {
                        try
                        {
                            report(new DeleteProgress
                            {
                                Completed = i + 1,
                                Total = items.Count,
                                CurrentPath = item.Path
                            });
                        }
                        catch
                        {
                            // Progress UI must not interrupt file operations.
                        }
                    }
                }
            }
            finally
            {
                watch.Stop();
                outcome.Duration = watch.Elapsed;
                if (writer != null)
                {
                    try
                    {
                        writer.WriteLine("------------------------------------------------------------");
                        writer.WriteLine("操作结束：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                        writer.WriteLine("耗时：" + outcome.Duration.TotalSeconds.ToString("0.0") + " 秒");
                        writer.WriteLine("共 " + outcome.Results.Count.ToString() + " 项；成功移入回收站或永久删除 "
                            + CountStatus(outcome.Results, DeleteResultStatus.Recycled).ToString() + " / "
                            + CountStatus(outcome.Results, DeleteResultStatus.PermanentlyDeleted).ToString()
                            + " 项，文件已不存在 " + CountStatus(outcome.Results, DeleteResultStatus.AlreadyMissing).ToString()
                            + " 项，失败或跳过 " + CountNotRemoved(outcome.Results).ToString() + " 项。");
                        writer.Dispose();
                    }
                    catch (Exception ex)
                    {
                        outcome.LogError = "写入操作日志时出错：" + ex.Message;
                        try { writer.Dispose(); } catch { }
                    }
                }
            }
            return outcome;
        }

        private static DeleteFileResult DeleteOne(SuggestionItem item, DeleteMode mode,
            IEnumerable<string> allowedRoots, string expectedVolumeIdentity)
        {
            DeleteFileResult result = new DeleteFileResult();
            result.Path = item == null ? string.Empty : item.Path;
            result.Size = item == null ? 0 : item.Size;
            if (item == null || string.IsNullOrEmpty(item.Path))
            {
                result.Status = DeleteResultStatus.BlockedBySafetyCheck;
                result.Message = "没有有效的文件路径。";
                return result;
            }

            if (!DriveCatalog.VolumeMatches(item.Path, expectedVolumeIdentity))
            {
                result.Status = DeleteResultStatus.BlockedBySafetyCheck;
                result.Message = "所选磁盘已更换或无法确认磁盘身份，已拒绝删除。请重新选择磁盘并扫描。";
                return result;
            }

            string fullPath;
            string error;
            bool missing;
            if (!PathSafety.TryValidateCleanupFile(item.Path, allowedRoots, out fullPath, out error, out missing))
            {
                if (missing)
                {
                    result.Status = DeleteResultStatus.AlreadyMissing;
                    result.Message = "扫描后文件已不在原位置，无需再处理。";
                }
                else
                {
                    result.Status = DeleteResultStatus.BlockedBySafetyCheck;
                    result.Message = error;
                }
                return result;
            }
            result.Path = fullPath;

            // If a file was replaced or edited after the scan, do not silently act on
            // something the user did not review.
            try
            {
                FileInfo info = new FileInfo(fullPath);
                if (!info.Exists)
                {
                    result.Status = DeleteResultStatus.AlreadyMissing;
                    result.Message = "扫描后文件已不在原位置，无需再处理。";
                    return result;
                }
                if (info.Length != item.Size || info.LastWriteTimeUtc != item.LastWriteUtc)
                {
                    result.Status = DeleteResultStatus.ChangedSinceScan;
                    result.Message = "文件在扫描后发生了变化，已跳过。请重新扫描并确认后再删除。";
                    return result;
                }
            }
            catch (Exception ex)
            {
                result.Status = DeleteResultStatus.Failed;
                result.Message = "无法读取文件信息：" + ex.Message;
                return result;
            }

            if (mode == DeleteMode.Recycle)
            {
                return RecycleOne(fullPath, result);
            }
            return DeletePermanently(fullPath, result);
        }

        private static DeleteFileResult RecycleOne(string fullPath, DeleteFileResult result)
        {
            string error = null;
            try
            {
                error = RunRecycleOnSta(fullPath);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            if (error == null && !File.Exists(fullPath))
            {
                result.Status = DeleteResultStatus.Recycled;
                result.Message = "已移到回收站。";
                return result;
            }

            if (!File.Exists(fullPath))
            {
                // If the file is gone despite an error code, report the observed fact.
                result.Status = DeleteResultStatus.Recycled;
                result.Message = "已移出原位置（系统未返回更多信息）。";
                return result;
            }

            result.Status = DeleteResultStatus.Failed;
            result.Message = "无法移到回收站：" + (error ?? "文件仍在原位置，可能被占用或回收站不可用。");
            return result;
        }

        private static DeleteFileResult DeletePermanently(string fullPath, DeleteFileResult result)
        {
            FileAttributes original;
            try { original = File.GetAttributes(fullPath); }
            catch (Exception ex)
            {
                result.Status = DeleteResultStatus.Failed;
                result.Message = "无法读取文件属性：" + ex.Message;
                return result;
            }

            if ((original & FileAttributes.ReparsePoint) != 0 || (original & FileAttributes.Directory) != 0)
            {
                result.Status = DeleteResultStatus.BlockedBySafetyCheck;
                result.Message = "路径包含符号链接或目录，已拒绝删除。";
                return result;
            }

            bool changedAttributes = false;
            try
            {
                if ((original & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(fullPath, original & ~FileAttributes.ReadOnly);
                    changedAttributes = true;
                }
                File.Delete(fullPath);
            }
            catch (FileNotFoundException)
            {
                result.Status = DeleteResultStatus.AlreadyMissing;
                result.Message = "文件在删除前已不存在。";
                return result;
            }
            catch (DirectoryNotFoundException)
            {
                result.Status = DeleteResultStatus.AlreadyMissing;
                result.Message = "文件所在目录已不存在。";
                return result;
            }
            catch (Exception ex)
            {
                if (changedAttributes)
                {
                    try { File.SetAttributes(fullPath, original); } catch { }
                }
                if (!File.Exists(fullPath))
                {
                    // It vanished concurrently; do not claim responsibility for deleting it.
                    result.Status = DeleteResultStatus.AlreadyMissing;
                    result.Message = "文件在删除时已不存在。";
                    return result;
                }
                result.Status = DeleteResultStatus.Failed;
                result.Message = "删除失败：" + FriendlyError(ex);
                return result;
            }

            if (File.Exists(fullPath))
            {
                result.Status = DeleteResultStatus.Failed;
                result.Message = "删除操作已返回，但文件仍在原位置。";
                return result;
            }

            result.Status = DeleteResultStatus.PermanentlyDeleted;
            result.Message = "已永久删除。";
            return result;
        }

        private static string FriendlyError(Exception ex)
        {
            if (ex is UnauthorizedAccessException)
            {
                return "没有足够权限，或文件受保护。可尝试以管理员身份运行，或关闭占用它的程序。";
            }
            if (ex is IOException)
            {
                return "文件可能正在被其他程序使用，或所在磁盘不可写。请关闭相关程序后重试。";
            }
            return ex.Message;
        }

        private static void WriteLogLine(StreamWriter writer, DeleteFileResult result, ref DeleteOutcome outcome)
        {
            if (writer == null) return;
            try
            {
                string status;
                switch (result.Status)
                {
                    case DeleteResultStatus.Recycled: status = "已移到回收站"; break;
                    case DeleteResultStatus.PermanentlyDeleted: status = "已永久删除"; break;
                    case DeleteResultStatus.AlreadyMissing: status = "已不存在"; break;
                    case DeleteResultStatus.ChangedSinceScan: status = "扫描后已变化"; break;
                    case DeleteResultStatus.BlockedBySafetyCheck: status = "安全检查拒绝"; break;
                    case DeleteResultStatus.NotProcessed: status = "未处理"; break;
                    default: status = "失败"; break;
                }
                writer.WriteLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + status + " | " + Fmt.Bytes(result.Size)
                    + " | " + result.Path);
                if (!string.IsNullOrEmpty(result.Message)) writer.WriteLine("    说明：" + result.Message);
            }
            catch (Exception ex)
            {
                outcome.LogError = "写入操作日志时出错：" + ex.Message;
            }
        }

        private static int CountStatus(List<DeleteFileResult> results, DeleteResultStatus status)
        {
            int count = 0;
            foreach (DeleteFileResult r in results) if (r.Status == status) count++;
            return count;
        }

        private static int CountNotRemoved(List<DeleteFileResult> results)
        {
            int count = 0;
            foreach (DeleteFileResult r in results)
            {
                if (!r.RemovedFromList) count++;
            }
            return count;
        }

        // ---------------------------------------------------------------------
        // Recycle Bin via IFileOperation with FOFX_RECYCLEONDELETE.
        // FOFX_RECYCLEONDELETE means "recycle or fail"; unlike legacy shell flags
        // there is no silent fallback to permanent deletion if the Recycle Bin is
        // disabled or the file is too large for it.
        // ---------------------------------------------------------------------

        private const uint FOF_ALLOWUNDO = 0x0040;
        private const uint FOF_NOCONFIRMATION = 0x0010;
        private const uint FOF_SILENT = 0x0004;
        private const uint FOF_NOERRORUI = 0x0400;
        private const uint FOFX_RECYCLEONDELETE = 0x00080000;
        private const uint CLSCTX_ALL = 23;
        private static readonly Guid CLSID_FileOperation = new Guid("3ad05575-8857-4850-9277-11b85bdb8e09");
        private static readonly Guid IID_IShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");

        private static string RunRecycleOnSta(string fullPath)
        {
            string error = null;
            Thread thread = new Thread(delegate()
            {
                try
                {
                    error = RecycleOnSta(fullPath);
                }
                catch (Exception ex)
                {
                    error = FriendlyError(ex);
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            return error;
        }

        private static string RecycleOnSta(string fullPath)
        {
            IFileOperation operation = null;
            IntPtr shellItem = IntPtr.Zero;
            try
            {
                Type type = Type.GetTypeFromCLSID(CLSID_FileOperation);
                if (type == null) return "当前系统不支持文件操作组件（IFileOperation）。";
                operation = (IFileOperation)Activator.CreateInstance(type);

                uint flags = FOF_ALLOWUNDO | FOFX_RECYCLEONDELETE | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI;
                CheckHr(operation.SetOperationFlags(flags), "设置回收站操作参数失败");

                Guid iid = IID_IShellItem;
                int hr = SHCreateItemFromParsingName(fullPath, IntPtr.Zero, ref iid, out shellItem);
                if (hr < 0 || shellItem == IntPtr.Zero)
                {
                    return "无法解析文件路径（HRESULT 0x" + hr.ToString("X8") + "）。";
                }

                CheckHr(operation.DeleteItem(shellItem, IntPtr.Zero), "加入回收站操作失败");
                CheckHr(operation.PerformOperations(), "回收站操作未完成");
                int aborted = 0;
                CheckHr(operation.GetAnyOperationsAborted(out aborted), "无法读取操作结果");
                if (aborted != 0) return "系统取消了这次回收站操作。";
                return null;
            }
            catch (COMException ex)
            {
                return "系统拒绝移到回收站（HRESULT 0x" + ex.ErrorCode.ToString("X8") + "）。"
                    + "文件可能被占用、超过回收站容量，或该磁盘的回收站不可用。";
            }
            catch (Exception ex)
            {
                return FriendlyError(ex);
            }
            finally
            {
                if (shellItem != IntPtr.Zero)
                {
                    try { Marshal.Release(shellItem); } catch { }
                }
                if (operation != null)
                {
                    try { Marshal.FinalReleaseComObject(operation); } catch { }
                }
            }
        }

        private static void CheckHr(int hr, string message)
        {
            if (hr < 0)
            {
                throw new COMException(message, hr);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHCreateItemFromParsingName")]
        private static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            ref Guid riid,
            out IntPtr ppv);

        [ComImport]
        [Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            [PreserveSig] int Advise(IntPtr pfops, out uint pdwCookie);
            [PreserveSig] int Unadvise(uint dwCookie);
            [PreserveSig] int SetOperationFlags(uint dwOperationFlags);
            [PreserveSig] int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string pszMessage);
            [PreserveSig] int SetProgressDialog(IntPtr popd);
            [PreserveSig] int SetProperties(IntPtr pproparray);
            [PreserveSig] int SetOwnerWindow(IntPtr hwndOwner);
            [PreserveSig] int ApplyPropertiesToItem(IntPtr psiItem);
            [PreserveSig] int ApplyPropertiesToItems(IntPtr punkItems);
            [PreserveSig] int RenameItem(IntPtr psiItem, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, IntPtr pfopsItem);
            [PreserveSig] int RenameItems(IntPtr pUnkItems, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);
            [PreserveSig] int MoveItem(IntPtr psiItem, IntPtr psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, IntPtr pfopsItem);
            [PreserveSig] int MoveItems(IntPtr punkItems, IntPtr psiDestinationFolder);
            [PreserveSig] int CopyItem(IntPtr psiItem, IntPtr psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszCopyName, IntPtr pfopsItem);
            [PreserveSig] int CopyItems(IntPtr punkItems, IntPtr psiDestinationFolder);
            [PreserveSig] int DeleteItem(IntPtr psiItem, IntPtr pfopsItem);
            [PreserveSig] int DeleteItems(IntPtr punkItems);
            [PreserveSig] int NewItem(IntPtr psiDestinationFolder, uint dwFileAttributes, [MarshalAs(UnmanagedType.LPWStr)] string pszName, [MarshalAs(UnmanagedType.LPWStr)] string pszTemplateName, IntPtr pfopsItem);
            [PreserveSig] int PerformOperations();
            [PreserveSig] int GetAnyOperationsAborted(out int pfAnyOperationsAborted);
        }
    }
}
