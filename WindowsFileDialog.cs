using System;
using System.Runtime.InteropServices;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
public class OpenFileName
{
    public int structSize = 0;
    public IntPtr dlgOwner = IntPtr.Zero;
    public IntPtr instance = IntPtr.Zero;
    public string filter = null;
    public string customFilter = null;
    public int maxCustFilter = 0;
    public int filterIndex = 0;
    public string file = null;
    public int maxFile = 0;
    public string fileTitle = null;
    public int maxFileTitle = 0;
    public string initialDir = null;
    public string title = null;
    public int flags = 0;
    public short fileOffset = 0;
    public short fileExtension = 0;
    public string defExt = null;
    public IntPtr custData = IntPtr.Zero;
    public IntPtr hook = IntPtr.Zero;
    public string templateName = null;
    public IntPtr reservedPtr = IntPtr.Zero;
    public int reservedInt = 0;
    public int flagsEx = 0;
}

public static class WindowsFileDialog
{
    [DllImport("comdlg32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool GetOpenFileName([In, Out] OpenFileName ofn);

    /// <summary>
    /// Abre uma janela de diálogo nativa para seleção de arquivos.
    /// No Editor do Unity, utiliza EditorUtility.OpenFilePanel.
    /// Em builds standalone Windows, utiliza a DLL nativa comdlg32.dll.
    /// </summary>
    public static string OpenFile(string title, string defaultPath, string extension)
    {
#if UNITY_EDITOR
        return EditorUtility.OpenFilePanel(title, defaultPath, extension);
#else
        OpenFileName ofn = new OpenFileName();
        ofn.structSize = Marshal.SizeOf(ofn);
        
        // Formata o filtro de extensão para a janela do Windows
        string filterStr = $"{extension.ToUpper()} Files (*.{extension})|*.{extension}|All Files (*.*)|*.*";
        ofn.filter = filterStr.Replace('|', '\0') + '\0';
        
        ofn.file = new string(new char[512]);
        ofn.maxFile = ofn.file.Length;
        ofn.fileTitle = new string(new char[64]);
        ofn.maxFileTitle = ofn.fileTitle.Length;
        ofn.initialDir = defaultPath.Replace('/', '\\');
        ofn.title = title;
        
        // Flags: OFN_EXPLORER | OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST
        ofn.flags = 0x00080000 | 0x00001000 | 0x00000800;

        if (GetOpenFileName(ofn))
        {
            return ofn.file;
        }
        return null;
#endif
    }
}
