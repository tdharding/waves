using System.IO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

/// <summary>
/// Tools > Scene and Assets > Recompile Scripts — reimports every script under Assets and asks
/// Unity to compile them all again.
///
/// For the times Unity leaves a newly added script out of its compile list (the scripts that use
/// it then fail with "does not exist" / CS0246 though the file and its .meta are there): a Reimport
/// of the script is what puts it back, and this does that for every script at once.
///
/// While scripts have compile errors Unity keeps the last working tools loaded, so this stays in
/// the menu to fix them.
/// </summary>
public static class RecompileScriptsTool
{
    [MenuItem("Tools/Scene and Assets/Recompile Scripts")]
    private static void RecompileScripts()
    {
        string[] scripts = Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories);

        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (string script in scripts)
                AssetDatabase.ImportAsset(script.Replace('\\', '/'), ImportAssetOptions.ForceUpdate);
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        CompilationPipeline.RequestScriptCompilation();
        Debug.Log($"[RecompileScripts] Reimported {scripts.Length} scripts and asked for a recompile.");
    }
}
