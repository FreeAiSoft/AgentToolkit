using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Agent.Core.Contracts;

namespace Agent.Toolkit.Wpf.Services
{
    /// <summary>
    /// WPF-compatible <see cref="IFolderPicker"/> backed by the modern Windows shell
    /// <c>IFileOpenDialog</c> configured with <c>FOS_PICKFOLDERS</c>. Unlike the legacy WinForms
    /// <c>FolderBrowserDialog</c>, this dialog has an address bar, supports pasting/typing a path
    /// and shows a "New folder" button, which is much more convenient for choosing a folder.
    /// </summary>
    public sealed class WpfFolderPicker : IFolderPicker
    {
        public static readonly WpfFolderPicker Instance = new WpfFolderPicker();

        public string PickFolder(string title, string initialDirectory)
        {
            var dialog = (IFileOpenDialog)new FileOpenDialogRCW();
            try
            {
                dialog.GetOptions(out var options);
                dialog.SetOptions(options | FosPickFolders | FosForceFilesystem | FosPathMustExist);
                dialog.SetTitle(string.IsNullOrWhiteSpace(title) ? "Select a folder" : title);

                if (!string.IsNullOrWhiteSpace(initialDirectory))
                {
                    var shellItem = CreateShellItem(initialDirectory);
                    if (shellItem != null)
                    {
                        try
                        {
                            dialog.SetFolder(shellItem);
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(shellItem);
                        }
                    }
                }

                var owner = ResolveOwnerHandle();
                if (dialog.Show(owner) != 0)
                    return null;

                dialog.GetResult(out var result);
                if (result == null)
                    return null;

                try
                {
                    result.GetDisplayName(SigdnFilesystemPath, out var path);
                    return string.IsNullOrWhiteSpace(path) ? null : path;
                }
                finally
                {
                    Marshal.ReleaseComObject(result);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(dialog);
            }
        }

        private static IShellItem CreateShellItem(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            var riid = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            var hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref riid, out var item);
            return hr == 0 ? item : null;
        }

        private static IntPtr ResolveOwnerHandle()
        {
            var window = Application.Current?.MainWindow;
            return window != null ? new WindowInteropHelper(window).Handle : IntPtr.Zero;
        }

        private const uint FosPickFolders = 0x00000020;
        private const uint FosForceFilesystem = 0x00000040;
        private const uint FosPathMustExist = 0x00000800;
        private const int SigdnFilesystemPath = unchecked((int)0x80058000);

        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRCW { }

        [ComImport, Guid("D57C7288-D4AD-4768-BE02-9D969532D960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
            void SetFileTypeIndex(uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise(IntPtr pfde, out uint pdwCookie);
            void Unadvise(uint dwCookie);
            void SetOptions(uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            [PreserveSig] int GetResult(out IShellItem ppsi);
            void AddPlace(IShellItem psi, uint fdap);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr pFilter);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(int sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            ref Guid riid,
            out IShellItem ppv);
    }
}
