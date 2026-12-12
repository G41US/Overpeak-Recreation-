using UnityEditor;
using UnityEngine;

namespace OverPeak.EditorTools
{
    /// <summary>Creates an original, deterministic primitive city blockout for gameplay prototyping.</summary>
    public static class CityBlockoutGenerator
    {
        private const string RootName = "Generated City Blockout";
        private const int BlocksPerSide = 4;
        private const float BlockSize = 34f;
        private const float RoadWidth = 10f;

        [MenuItem("OverPeak/World/Generate City Blockout")]
        public static void Generate()
        {
            var existing = GameObject.Find(RootName);
            if (existing != null && !EditorUtility.DisplayDialog("Replace city blockout?", "The existing generated blockout will be deleted.", "Replace", "Cancel")) return;
            if (existing != null) Undo.DestroyObjectImmediate(existing);

            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Generate city blockout");
            var ground = CreatePrimitive(root.transform, PrimitiveType.Plane, "City Ground",
                new Vector3(0f, -0.12f, 0f), new Vector3(BlocksPerSide * BlockSize / 10f, 1f, BlocksPerSide * BlockSize / 10f));
            ground.GetComponent<Renderer>().sharedMaterial = MakeMaterial("Ground", new Color(0.18f, 0.2f, 0.21f));

            float half = BlocksPerSide * BlockSize * 0.5f;
            for (int i = 0; i <= BlocksPerSide; i++)
            {
                float offset = -half + i * BlockSize;
                CreatePrimitive(root.transform, PrimitiveType.Cube, "North-South Road",
                    new Vector3(offset, -0.02f, 0f), new Vector3(RoadWidth, 0.12f, BlocksPerSide * BlockSize));
                CreatePrimitive(root.transform, PrimitiveType.Cube, "East-West Road",
                    new Vector3(0f, -0.015f, offset), new Vector3(BlocksPerSide * BlockSize, 0.12f, RoadWidth));
            }

            var random = new System.Random(481516);
            for (int x = 0; x < BlocksPerSide; x++)
            for (int z = 0; z < BlocksPerSide; z++)
            {
                float cx = -half + (x + 0.5f) * BlockSize;
                float cz = -half + (z + 0.5f) * BlockSize;
                CreateBlock(root.transform, random, cx, cz, x, z);
            }

            Selection.activeGameObject = root;
            Debug.Log("Generated original city blockout. Buildings are placeholder primitives; add colliders, interiors, art and navigation before production use.");
        }

        private static void CreateBlock(Transform root, System.Random random, float cx, float cz, int x, int z)
        {
            float plot = (BlockSize - RoadWidth) * 0.5f;
            int count = 2 + random.Next(0, 3);
            for (int i = 0; i < count; i++)
            {
                float width = 5f + (float)random.NextDouble() * 6f;
                float depth = 5f + (float)random.NextDouble() * 6f;
                float height = 8f + (float)random.NextDouble() * 32f;
                float px = cx + ((float)random.NextDouble() - 0.5f) * (plot - width);
                float pz = cz + ((float)random.NextDouble() - 0.5f) * (plot - depth);
                var building = CreatePrimitive(root, PrimitiveType.Cube, "Building " + x + "-" + z + "-" + i,
                    new Vector3(px, height * 0.5f, pz), new Vector3(width, height, depth));
                var renderer = building.GetComponent<Renderer>();
                float shade = 0.28f + (float)random.NextDouble() * 0.25f;
                renderer.sharedMaterial = MakeMaterial("Facade", new Color(shade, shade * 1.05f, shade * 1.12f));
                CreatePrimitive(building.transform, PrimitiveType.Cube, "Roof Detail",
                    new Vector3(0f, 0.52f, 0f), new Vector3(0.82f, 0.035f, 0.82f));
            }
        }

        private static GameObject CreatePrimitive(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 scale)
        {
            var obj = GameObject.CreatePrimitive(type);
            Undo.RegisterCreatedObjectUndo(obj, "Create city blockout object");
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            return obj;
        }

        private static Material MakeMaterial(string name, Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader) { name = "Blockout " + name, color = color };
            return material;
        }
    }
}