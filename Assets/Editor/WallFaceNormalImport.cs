using UnityEditor;

/// <summary>
/// Imports a wall face's baked normal map (…_WallFaceNormal.png, from Tools/Blender/export_wall_face.py)
/// the way the stone shader reads it: plain linear colour, red/green/blue straight along the face's
/// right/up/out. Imported as a Normal Map instead, Unity would repack it as a tangent-space map and
/// the directions would come out wrong.
/// </summary>
public class WallFaceNormalImport : AssetPostprocessor
{
    public const string Suffix = "_WallFaceNormal.png";

    private void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').EndsWith(Suffix)) return;

        var importer = (TextureImporter)assetImporter;
        importer.textureType        = TextureImporterType.Default;
        importer.sRGBTexture        = false;
        importer.alphaSource        = TextureImporterAlphaSource.None;
        importer.mipmapEnabled      = true;
        importer.wrapMode           = UnityEngine.TextureWrapMode.Clamp;
        importer.maxTextureSize     = 2048;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
    }
}
