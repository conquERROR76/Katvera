using System.Runtime.InteropServices;

namespace Katvera.Core;

internal static class RecycleBin
{
    public static void Move(string folder)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { Recycle(folder); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new IOException("Geri Dönüşüm Kutusu'na taşınamadı.", failure).WithText("Geri Dönüşüm Kutusu'na taşınamadı.", "Could not recycle the folder.");
    }

    private static void Recycle(string path)
    {
        var type = Type.GetTypeFromCLSID(new("3AD05575-8857-4850-9277-11B85BDB8E09"), true)!;
        var operation = (IFileOperation)Activator.CreateInstance(type)!;
        try
        {
            Guid iid = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            SHCreateItemFromParsingName(path, 0, ref iid, out var item);
            try
            {
                const uint recycleOnDelete = 0x00080000, noErrorUi = 0x400, silent = 4, noConfirmation = 0x10;
                operation.SetOperationFlags(recycleOnDelete | noErrorUi | silent | noConfirmation);
                operation.DeleteItem(item, new RecycleGuard());
                operation.PerformOperations();
                operation.GetAnyOperationsAborted(out var aborted);
                if (aborted || Directory.Exists(path)) throw new IOException(path);
            }
            finally { Marshal.ReleaseComObject(item); }
        }
        finally { Marshal.ReleaseComObject(operation); }
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem { }

    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, nint context, ref Guid iid, out IShellItem item);

    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        void Advise(); void Unadvise();
        void SetOperationFlags(uint flags);
        void SetProgressMessage(); void SetProgressDialog(); void SetProperties(); void SetOwnerWindow();
        void ApplyPropertiesToItem(); void ApplyPropertiesToItems(); void RenameItem(); void RenameItems();
        void MoveItem(); void MoveItems(); void CopyItem(); void CopyItems();
        void DeleteItem(IShellItem item, IFileOperationProgressSink sink);
        void DeleteItems(); void NewItem();
        void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class RecycleGuard : IFileOperationProgressSink
    {
        public void PreDeleteItem(uint flags, nint item)
        {
            const uint recycle = 0x80;
            if ((flags & recycle) == 0) throw new OperationCanceledException();
        }
        public void PostDeleteItem(uint flags, nint item, int result, nint created) => Marshal.ThrowExceptionForHR(result);
        public void StartOperations() { }
        public void FinishOperations(int result) { }
        public void PreRenameItem(uint flags, nint item, nint name) { }
        public void PostRenameItem(uint flags, nint item, nint name, int result, nint created) { }
        public void PreMoveItem(uint flags, nint item, nint dest, nint name) { }
        public void PostMoveItem(uint flags, nint item, nint dest, nint name, int result, nint created) { }
        public void PreCopyItem(uint flags, nint item, nint dest, nint name) { }
        public void PostCopyItem(uint flags, nint item, nint dest, nint name, int result, nint created) { }
        public void PreNewItem(uint flags, nint dest, nint name) { }
        public void PostNewItem(uint flags, nint dest, nint name, nint template, uint attrs, int result, nint created) { }
        public void UpdateProgress(uint total, uint completed) { }
        public void ResetTimer() { }
        public void PauseTimer() { }
        public void ResumeTimer() { }
    }
}

[ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IFileOperationProgressSink
{
    void StartOperations(); void FinishOperations(int result);
    void PreRenameItem(uint flags, nint item, nint name);
    void PostRenameItem(uint flags, nint item, nint name, int result, nint created);
    void PreMoveItem(uint flags, nint item, nint dest, nint name);
    void PostMoveItem(uint flags, nint item, nint dest, nint name, int result, nint created);
    void PreCopyItem(uint flags, nint item, nint dest, nint name);
    void PostCopyItem(uint flags, nint item, nint dest, nint name, int result, nint created);
    void PreDeleteItem(uint flags, nint item);
    void PostDeleteItem(uint flags, nint item, int result, nint created);
    void PreNewItem(uint flags, nint dest, nint name);
    void PostNewItem(uint flags, nint dest, nint name, nint template, uint attrs, int result, nint created);
    void UpdateProgress(uint total, uint completed);
    void ResetTimer(); void PauseTimer(); void ResumeTimer();
}

