using System;
using UnityEngine;

namespace ValheimNpcCompanions
{
    // Generated once on the registered prefab; instances share the meshes and materials.
    internal static class AlarmBellVisual
    {
        private const string VisualName = "Crist_AlarmBellVisual";
        private static AudioClip ringClip;

        internal static void Build(GameObject prefab)
        {
            if (!prefab || prefab.transform.Find(VisualName)) return;
            Material original = null;
            // Preserve network, wear and piece components; replace the sign's visible and solid shapes.
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                if (!original && renderer.sharedMaterial) original = renderer.sharedMaterial;
                renderer.enabled = false;
            }
            foreach (var canvas in prefab.GetComponentsInChildren<Canvas>(true)) canvas.enabled = false;
            foreach (var collider in prefab.GetComponentsInChildren<Collider>(true)) collider.enabled = false;

            var root = new GameObject(VisualName);
            root.layer = prefab.layer;
            root.transform.SetParent(prefab.transform, false);
            var wood = MaterialFor("Alarm bell timber", new Color(.24f, .12f, .055f), .03f, .16f, original);
            var bronze = MaterialFor("Alarm bell bronze", new Color(.64f, .37f, .12f), .78f, .48f, original);
            var iron = MaterialFor("Alarm bell iron", new Color(.12f, .13f, .13f), .65f, .24f, original);
            var rope = MaterialFor("Alarm bell rope", new Color(.47f, .34f, .18f), 0f, .08f, original);

            Part(root.transform, "Left timber", PrimitiveType.Cube, new Vector3(-.62f,.9f,0), new Vector3(.17f,1.8f,.22f), wood, true);
            Part(root.transform, "Right timber", PrimitiveType.Cube, new Vector3(.62f,.9f,0), new Vector3(.17f,1.8f,.22f), wood, true);
            Part(root.transform, "Crossbeam", PrimitiveType.Cube, new Vector3(0,1.79f,0), new Vector3(1.55f,.19f,.26f), wood, true);
            Part(root.transform, "Left foot", PrimitiveType.Cube, new Vector3(-.62f,.06f,0), new Vector3(.29f,.12f,.7f), wood, true);
            Part(root.transform, "Right foot", PrimitiveType.Cube, new Vector3(.62f,.06f,0), new Vector3(.29f,.12f,.7f), wood, true);
            var left = Part(root.transform, "Left brace", PrimitiveType.Cube, new Vector3(-.43f,1.55f,0), new Vector3(.12f,.49f,.16f), wood, true);
            left.transform.localRotation = Quaternion.Euler(0,0,-43);
            var right = Part(root.transform, "Right brace", PrimitiveType.Cube, new Vector3(.43f,1.55f,0), new Vector3(.12f,.49f,.16f), wood, true);
            right.transform.localRotation = Quaternion.Euler(0,0,43);
            Part(root.transform, "Hanger", PrimitiveType.Cylinder, new Vector3(0,1.58f,0), new Vector3(.075f,.15f,.075f), iron);

            // A closed, hollow lathed shell: crown, curved shoulder, flared lip, inner wall.
            var bell = new GameObject("Bronze bell");
            bell.layer = prefab.layer;
            bell.transform.SetParent(root.transform, false);
            bell.AddComponent<MeshFilter>().sharedMesh = BellMesh();
            bell.AddComponent<MeshRenderer>().sharedMaterial = bronze;
            var bellCollider = bell.AddComponent<BoxCollider>();
            bellCollider.center = new Vector3(0, 1.15f, 0);
            bellCollider.size = new Vector3(.84f, .8f, .84f);
            Part(root.transform, "Clapper stem", PrimitiveType.Cylinder, new Vector3(0,.99f,0), new Vector3(.035f,.24f,.035f), iron);
            Part(root.transform, "Clapper", PrimitiveType.Sphere, new Vector3(0,.76f,0), new Vector3(.16f,.16f,.16f), iron);
            Part(root.transform, "Pull rope", PrimitiveType.Cylinder, new Vector3(.16f,.49f,.16f), new Vector3(.025f,.3f,.025f), rope);
            Part(root.transform, "Rope grip", PrimitiveType.Sphere, new Vector3(.16f,.18f,.16f), new Vector3(.065f,.085f,.065f), rope);
            foreach (float side in new[] { -.62f, .62f })
                foreach (float height in new[] { .3f, 1.62f })
                    Part(root.transform, "Iron frame band", PrimitiveType.Cube, new Vector3(side,height,0), new Vector3(.185f,.065f,.235f), iron);

            var source = root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 4f;
            source.maxDistance = 85f;
            source.dopplerLevel = 0f;
            source.volume = .85f;
        }

        internal static void Ring(GameObject bell)
        {
            if (!bell) return;
            var visual = bell.transform.Find(VisualName);
            var source = visual ? visual.GetComponent<AudioSource>() : null;
            if (!source) return;
            if (!ringClip) ringClip = MakeRing();
            source.PlayOneShot(ringClip);
        }

        private static Material MaterialFor(string name, Color color, float metal, float smooth, Material fallback)
        {
            var shader = Shader.Find("Standard");
            var material = shader ? new Material(shader) : fallback ? new Material(fallback) : null;
            if (!material) throw new InvalidOperationException("No shader available for alarm bell materials.");
            material.name = name;
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", null);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metal);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smooth);
            return material;
        }

        private static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material, bool solid = false)
        {
            var part = GameObject.CreatePrimitive(type);
            part.layer = parent.gameObject.layer;
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            var collider = part.GetComponent<Collider>();
            if (collider && !solid) UnityEngine.Object.DestroyImmediate(collider);
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part;
        }

        private static Mesh BellMesh()
        {
            const int segments = 48;
            var profile = new[] {
                new Vector2(0,1.48f), new Vector2(.13f,1.48f), new Vector2(.21f,1.42f),
                new Vector2(.25f,1.32f), new Vector2(.27f,1.12f), new Vector2(.32f,.94f),
                new Vector2(.40f,.86f), new Vector2(.42f,.81f), new Vector2(.42f,.77f),
                new Vector2(.36f,.77f), new Vector2(.35f,.83f), new Vector2(.28f,.92f),
                new Vector2(.22f,1.12f), new Vector2(.20f,1.30f), new Vector2(.16f,1.37f),
                new Vector2(0,1.40f)
            };
            var vertices = new Vector3[profile.Length * (segments + 1)];
            var uv = new Vector2[vertices.Length];
            for (int row = 0; row < profile.Length; row++)
                for (int side = 0; side <= segments; side++)
                {
                    float angle = side * Mathf.PI * 2f / segments;
                    int index = row * (segments + 1) + side;
                    vertices[index] = new Vector3(Mathf.Cos(angle)*profile[row].x, profile[row].y, Mathf.Sin(angle)*profile[row].x);
                    uv[index] = new Vector2(side/(float)segments, row/(float)(profile.Length-1));
                }
            var triangles = new int[(profile.Length - 1) * segments * 6];
            int cursor = 0;
            for (int row = 0; row < profile.Length - 1; row++)
                for (int side = 0; side < segments; side++)
                {
                    int a = row * (segments+1) + side, b = a + segments+1;
                    triangles[cursor++] = a; triangles[cursor++] = a+1; triangles[cursor++] = b;
                    triangles[cursor++] = a+1; triangles[cursor++] = b+1; triangles[cursor++] = b;
                }
            var mesh = new Mesh { name = "Procedural bronze alarm bell" };
            mesh.vertices = vertices; mesh.uv = uv; mesh.triangles = triangles;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static AudioClip MakeRing()
        {
            const int rate = 22050, seconds = 4;
            var samples = new float[rate * seconds];
            var partials = new[] { 1f, 2.01f, 2.73f, 4.07f, 5.43f, 6.79f };
            var weights = new[] { .4f, .24f, .16f, .10f, .065f, .035f };
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i/(float)rate, value = 0f;
                for (int p = 0; p < partials.Length; p++)
                    value += weights[p] * Mathf.Sin(2f*Mathf.PI*440f*partials[p]*t) * Mathf.Exp(-t*(1.3f+p*.35f));
                samples[i] = value * Mathf.Min(1f,t*160f) * Mathf.Clamp01((seconds-t)*10f);
            }
            var clip = AudioClip.Create("Procedural alarm bell strike", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
