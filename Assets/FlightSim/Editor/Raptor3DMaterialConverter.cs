using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.Rendering.Universal;
using UnityEngine;
using UnityEngine.Rendering;

namespace FlightSim.EditorTools
{
    /// <summary>
    /// Converts the Raptor3D FA_N26 materials (built-in Standard shader, pink in URP) to "Universal Render Pipeline/Lit".
    /// Uses URP's own StandardUpgrader (the same mapping as the Render Pipeline Converter: _MainTex -> _BaseMap,
    /// _Color -> _BaseColor, _Glossiness -> _Smoothness, ...), then makes sure the normal-map and emission keywords match
    /// the textures and colours. Only the listed folders are touched. Safe to run again: URP materials are skipped.
    /// Unity.exe -batchmode -nographics -quit -projectPath . -executeMethod FlightSim.EditorTools.Raptor3DMaterialConverter.Convert
    /// </summary>
    public static class Raptor3DMaterialConverter
    {
        public static readonly string[] Folders =
        {
            "Assets/Raptor3D/FA_N26/Materials",
            "Assets/Raptor3D/FA_N26/Scenes/Material",
        };

        private const string LitShader = "Universal Render Pipeline/Lit";

        [MenuItem("FlightSim/Convert Raptor3D Materials to URP")]
        public static void Convert()
        {
            var folders = new List<string>();
            foreach (string f in Folders)
                if (AssetDatabase.IsValidFolder(f)) folders.Add(f);
            if (folders.Count == 0)
            {
                Debug.Log("Raptor3DMaterialConverter: no Raptor3D folders, nothing to do");
                return;
            }

            int converted = 0, skipped = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", folders.ToArray()))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;
                if (mat.shader != null && mat.shader.name == LitShader)
                {
                    skipped++;
                    continue;
                }
                string oldShader = mat.shader != null ? mat.shader.name : "";
                if (oldShader != "Standard" && oldShader != "Standard (Specular setup)")
                {
                    Debug.LogWarning("Raptor3DMaterialConverter: " + path + " uses '" + oldShader + "', left as is");
                    continue;
                }

                MaterialUpgrader.Upgrade(mat, new StandardUpgrader(oldShader), MaterialUpgrader.UpgradeFlags.None);
                FixKeywords(mat);
                EditorUtility.SetDirty(mat);
                converted++;
                Debug.Log("Raptor3DMaterialConverter: " + path + " " + oldShader + " -> " + mat.shader.name);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Raptor3DMaterialConverter: converted " + converted + ", already URP " + skipped);
        }

        /// <summary>Normal map and emission keywords, which the upgrader leaves to the material inspector.</summary>
        private static void FixKeywords(Material mat)
        {
            CoreUtils.SetKeyword(mat, "_NORMALMAP", mat.GetTexture("_BumpMap") != null);
            CoreUtils.SetKeyword(mat, "_METALLICSPECGLOSSMAP", mat.GetTexture("_MetallicGlossMap") != null);

            Color e = mat.GetColor("_EmissionColor");
            bool emissive = e.maxColorComponent > 0f;
            CoreUtils.SetKeyword(mat, "_EMISSION", emissive);
            mat.globalIlluminationFlags = emissive ? MaterialGlobalIlluminationFlags.RealtimeEmissive
                                                   : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }
    }
}
