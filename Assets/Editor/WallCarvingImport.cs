using UnityEditor;

/// <summary>
/// Imports every picture in the WallCarvings folder the way the stone shader reads a carving: as
/// plain linear colour with its transparency kept. Imported as a Normal Map instead, Unity packs
/// the picture and throws the transparency away, and the carving would cover its whole square.
/// </summary>
public class WallCarvingImport : AssetPostprocessor
{
    public const string Folder = "Assets/TextureMatShader/WallCarvings";

    private void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').StartsWith(Folder + "/")) return;

        var importer = (TextureImporter)assetImporter;
        importer.textureType         = TextureImporterType.Default;
        importer.sRGBTexture         = false;
        importer.alphaSource         = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.mipmapEnabled       = true;
        importer.wrapMode            = UnityEngine.TextureWrapMode.Clamp;
        importer.textureCompression  = TextureImporterCompression.CompressedHQ;
    }
}
