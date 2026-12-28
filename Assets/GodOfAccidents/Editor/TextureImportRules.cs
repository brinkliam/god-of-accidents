using UnityEditor;

namespace GOA.EditorTools
{
    /// <summary>Import settings for the few painted/scanned textures the game uses.</summary>
    public class TextureImportRules : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("GodOfAccidents/Resources/Textures/")) return;
            var t = (TextureImporter)assetImporter;
            t.textureType = TextureImporterType.Default;
            t.mipmapEnabled = true;
            t.anisoLevel = 2;
            t.textureCompression = TextureImporterCompression.Uncompressed;
            if (assetPath.EndsWith("GroundDetail.png"))
            {
                t.sRGBTexture = false;              // data, not colour: 0.5 means "no change"
                t.wrapMode = UnityEngine.TextureWrapMode.Repeat;
                t.maxTextureSize = 512;
            }
            else if (assetPath.EndsWith("SmokeAtlas.png") || assetPath.EndsWith("Feelings.png"))
            {
                t.alphaIsTransparency = true;
                t.wrapMode = UnityEngine.TextureWrapMode.Clamp;
                t.maxTextureSize = 512;
            }
        }
    }
}
