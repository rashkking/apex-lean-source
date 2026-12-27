using UnityEngine;
namespace ApexLean.Gameplay
{
    /// PhysVis2 rider/bike readability pass. The hero suit/helmet
    /// textures are good but rendered near-black from the chase cam
    /// ("hitam blob" playtest): recolor per mesh name (paneled
    /// red/black/white suit, white helmet + red stripe, dark visor,
    /// light sliders/gloves/boots), add a big procedural back number
    /// plate (KING YARRR / 27, original) + tail plate, exhaust can,
    /// red rim accent. Rivals get per-code suit/helmet tint so the
    /// pack reads as five different riders. Original livery only.
    public static class HeroDetail
    {
        static Material Mat(Color c, float gloss = 0.35f, float emission = 0f,
                            float metallic = 0f)
        {
            var m = new Material(Shader.Find("Standard"));
            m.color = c; m.SetFloat("_Metallic", metallic); m.SetFloat("_Glossiness", gloss);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * emission);
            }
            return m;
        }
        static Texture2D _weave;
        static Texture2D Weave()
        {
            if (_weave != null) return _weave;
            const int W = 128;
            _weave = new Texture2D(W, W, TextureFormat.RGBA32, true);
            var px = new Color[W * W];
            for (int y = 0; y < W; y++) for (int x = 0; x < W; x++)
            {
                float v = 0.90f + ((x + y) % 4 < 2 ? 0.10f : 0f)
                        + (x % 16 == 0 || y % 16 == 0 ? -0.16f : 0f); // weave + stitch grid
                px[y * W + x] = new Color(v, v, v, 1f);
            }
            _weave.SetPixels(px); _weave.Apply();
            _weave.wrapMode = TextureWrapMode.Repeat; _weave.anisoLevel = 8;
            return _weave;
        }
        static Material SuitMat(Color c, float gloss = 0.42f)
        {
            var m = Mat(c, gloss, 0.07f);
            m.mainTexture = Weave(); m.mainTextureScale = new Vector2(3f, 3f);
            return m;
        }
        static Transform FindDeep(Transform t, string name)
        {
            if (t == null) return null;
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = FindDeep(c, name); if (r != null) return r; }
            return null;
        }
        static void Paint(Transform root, string mesh, Material m)
        {
            var t = FindDeep(root, mesh);
            if (t == null) return;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
            }
        }
        static void PaintContains(Transform root, string part, Material m)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r.name.ToLowerInvariant().Contains(part))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = m;
                    r.sharedMaterials = mats;
                }
        }

        public static readonly Color[] RivalColors =
        {
            new Color(0.14f, 0.34f, 0.76f), new Color(0.85f, 0.66f, 0.12f),
            new Color(0.14f, 0.56f, 0.28f), new Color(0.44f, 0.22f, 0.68f),
            new Color(0.10f, 0.56f, 0.58f),
            new Color(0.82f, 0.42f, 0.12f), new Color(0.78f, 0.34f, 0.56f),
            new Color(0.86f, 0.86f, 0.88f), new Color(0.10f, 0.10f, 0.13f),
            new Color(0.48f, 0.68f, 0.14f),
        };

        /// hero=true: player. rivalIdx 0..9 tints suit/helmet per code.
        public static void Apply(Transform lean, GameObject bike, GameObject rider,
                                 bool hero, int rivalIdx)
        {
            GarageConfig.Load();
            Color accent = hero ? GarageConfig.LiveryColor
                                : RivalColors[Mathf.Clamp(rivalIdx, 0, RivalColors.Length - 1)];
            // Stage E plain bright materials, emission 0.10 (reverted
            // two-tone/weave/showcase detail per user)
            var accentM = Mat(accent, 0.42f, 0.10f);
            var whiteM = Mat(new Color(0.94f, 0.95f, 0.97f), 0.42f, 0.08f);
            var darkM = Mat(new Color(0.09f, 0.10f, 0.14f), 0.38f, 0.03f);
            var sliderM = Mat(new Color(0.92f, 0.93f, 0.96f), 0.55f, 0.08f);
            var visorM = Mat(new Color(0.03f, 0.06f, 0.11f), 0.85f, 0.03f);
            Transform rr = rider.transform;

            if (hero)
            {
                // Athletic two-tone BRIGHT suit panels + weave texture:
                // suit colour torso/thighs/upper arms, white chest yoke/
                // forearms/shins, dark pelvis/knee/elbow joints.
                var suitM = SuitMat(GarageConfig.SuitColor);
                var suitWhiteM = SuitMat(new Color(0.94f, 0.95f, 0.97f));
                var helmetM = Mat(GarageConfig.HelmetColor, 0.65f, 0.08f);
                foreach (string s in new[] { "shoulder_padL", "shoulder_padR",
                    "thighL_mesh", "thighR_mesh",
                    "upperArmL_mesh", "upperArmR_mesh",
                    "torso", "speed_hump", "back_plate", "chest_protector" })
                    Paint(rr, s, suitM);
                foreach (string s in new[] { "chest_mesh",
                    "forearmL_mesh", "forearmR_mesh",
                    "shinL_mesh", "shinR_mesh" })
                    Paint(rr, s, suitWhiteM);
                foreach (string s in new[] { "pelvis_mesh", "neck_mesh",
                    "elbow_padL", "elbow_padR", "kneeL_mesh", "kneeR_mesh" })
                    Paint(rr, s, darkM);
                foreach (string s in new[] { "boot_cuffL", "boot_cuffR" })
                    Paint(rr, s, accentM);
                foreach (string s in new[] { "gloveL", "gloveR" }) Paint(rr, s, suitM);
                foreach (string s in new[] { "bootL", "bootR" }) Paint(rr, s, darkM);
                foreach (string s in new[] { "knee_sliderL", "knee_sliderR",
                    "elbow_sliderL", "elbow_sliderR", "toe_sliderL", "toe_sliderR" })
                    Paint(rr, s, sliderM);
                Paint(rr, "helmet", helmetM);
                Paint(rr, "helmet_spoiler", accentM);
                Paint(rr, "helmet_stripe", accentM);
                Paint(rr, "visor", visorM);
                AddBackPlate(rr);
                AddBikeDetail(lean, bike.transform, accentM, whiteM);
            }
            else
            {
                // Rival = hero athletic rider + hero bike, repainted in
                // rival colour (suit/helmet/livery), own back number.
                var suitM = SuitMat(accent);
                var suitWhiteM = SuitMat(new Color(0.94f, 0.95f, 0.97f));
                foreach (string s in new[] { "shoulder_padL", "shoulder_padR",
                    "thighL_mesh", "thighR_mesh",
                    "upperArmL_mesh", "upperArmR_mesh",
                    "torso", "speed_hump", "back_plate", "chest_protector",
                    "gloveL", "gloveR" })
                    Paint(rr, s, suitM);
                foreach (string s in new[] { "chest_mesh",
                    "forearmL_mesh", "forearmR_mesh",
                    "shinL_mesh", "shinR_mesh" })
                    Paint(rr, s, suitWhiteM);
                foreach (string s in new[] { "pelvis_mesh", "neck_mesh",
                    "elbow_padL", "elbow_padR", "kneeL_mesh", "kneeR_mesh",
                    "bootL", "bootR" })
                    Paint(rr, s, darkM);
                foreach (string s in new[] { "boot_cuffL", "boot_cuffR",
                    "helmet_spoiler", "helmet_stripe" })
                    Paint(rr, s, accentM);
                foreach (string s in new[] { "knee_sliderL", "knee_sliderR",
                    "elbow_sliderL", "elbow_sliderR", "toe_sliderL", "toe_sliderR" })
                    Paint(rr, s, sliderM);
                Paint(rr, "helmet", Mat(accent, 0.65f, 0.08f));
                Paint(rr, "visor", visorM);
                int[] rivalNums = { 4, 12, 33, 41, 55, 63, 72, 88, 93, 99 };
                AddBackPlate(rr, rivalNums[Mathf.Clamp(rivalIdx, 0, 9)], accent);
                AddBikeDetail(lean, bike.transform, accentM, whiteM);
            }
            Debug.Log("[ApexLean] HeroDetail hero=" + hero + " rival=" + rivalIdx);
        }

        /// Big original back plate: red KING YARRR band over huge 27,
        /// drawn pixel-wise (block digits) so it reads from chase cam.
        static readonly System.Collections.Generic.List<Material> _plateMats =
            new System.Collections.Generic.List<Material>();
        static readonly string[][] DigitGlyphs =
        {
            new[]{"01110","10001","10011","10101","11001","10001","01110"}, // 0
            new[]{"00100","01100","00100","00100","00100","00100","01110"}, // 1
            new[]{"01110","10001","00001","00010","00100","01000","11111"}, // 2
            new[]{"11111","00010","00100","00010","00001","10001","01110"}, // 3
            new[]{"00010","00110","01010","10010","11111","00010","00010"}, // 4
            new[]{"11111","10000","11110","00001","00001","10001","01110"}, // 5
            new[]{"00110","01000","10000","11110","10001","10001","01110"}, // 6
            new[]{"11111","00001","00010","00100","01000","01000","01000"}, // 7
            new[]{"01110","10001","10001","01110","10001","10001","01110"}, // 8
            new[]{"01110","10001","10001","01111","00001","00010","01100"}, // 9
        };
        static Texture2D PlateTexture() { return PlateTexture(GarageConfig.Number, GarageConfig.LiveryColor); }
        static Texture2D PlateTexture(int number, Color bandCol)
        {
            const int W = 256, H = 256;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true);
            var px = new Color[W * H];
            Color band = bandCol;
            Color white = new Color(0.97f, 0.97f, 0.98f);
            Color black = new Color(0.05f, 0.05f, 0.07f);
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                Color c = white;
                if (y > H - 52) c = band;               // top band (v up)
                if (y < 26) c = black;                   // bottom band
                if (x < 8 || x > W - 9) c = black;       // side frame
                const int R = 34;
                int cx = x < R ? R : x > W - 1 - R ? W - 1 - R : x;
                int cy = y < R ? R : y > H - 1 - R ? H - 1 - R : y;
                int dx = x - cx, dy = y - cy;
                if (dx * dx + dy * dy > R * R) c.a = 0f;
                px[y * W + x] = c;
            }
            string num = number.ToString();
            if (num.Length == 1)
                DrawDigit(px, W, H, DigitGlyphs[num[0] - '0'], 77, 44, 17, black);
            else
            {
                DrawDigit(px, W, H, DigitGlyphs[num[0] - '0'], 132, 44, 17, black);
                DrawDigit(px, W, H, DigitGlyphs[num[1] - '0'], 22, 44, 17, black);
            }
            // KING YARRR hint: white dashes in band
            for (int i = 0; i < 9; i++)
                for (int y = H - 40; y < H - 18; y++)
                    for (int x = 26 + i * 24; x < 26 + i * 24 + 13; x++)
                        if (x < W && y < H) px[y * W + x] = white;
            t.SetPixels(px); t.Apply();
            t.anisoLevel = 8;
            return t;
        }
        static void DrawDigit(Color[] px, int W, int H, string[] rows,
                              int ox, int oy, int cell, Color c)
        {
            for (int r = 0; r < 7; r++)
                for (int col = 0; col < 5; col++)
                {
                    if (rows[r][col] != '1') continue;
                    int x0 = ox + (4 - col) * cell, y0 = oy + (6 - r) * cell; // mirrored for rear-facing quad
                    for (int y = y0; y < y0 + cell - 2; y++)
                        for (int x = x0; x < x0 + cell - 2; x++)
                            if (x >= 0 && x < W && y >= 0 && y < H) px[y * W + x] = c;
                }
        }

        /// Curved number patch that hugs a surface: segmented grid
        /// wrapped around the torso/tail (edges bend forward), top and
        /// bottom tuck forward following the hump/tail slope, width
        /// tapers like a printed suit number. Local +Z = outward
        /// (rear after the 180 yaw), centre proud, edges wrap away.
        static GameObject CurvedPatch(string name, float width, float height,
            float wrapDeg, float vertCurve, float taperTop, float taperBottom,
            Texture2D plateTex = null)
        {
            const int SX = 16, SY = 12;
            float wrap = wrapDeg * Mathf.Deg2Rad;
            float radius = (width * 0.5f) / Mathf.Max(0.2f, Mathf.Sin(wrap));
            var verts = new Vector3[(SX + 1) * (SY + 1)];
            var uvs = new Vector2[verts.Length];
            for (int j = 0; j <= SY; j++)
            {
                float v = j / (float)SY * 2f - 1f;              // -1 bottom..1 top
                float taper = v > 0f ? Mathf.Lerp(1f, taperTop, v)
                                     : Mathf.Lerp(1f, taperBottom, -v);
                for (int i = 0; i <= SX; i++)
                {
                    float u = i / (float)SX * 2f - 1f;          // -1..1 across
                    float ang = u * wrap;
                    float x = Mathf.Sin(ang) * radius * taper;
                    float z = (Mathf.Cos(ang) - 1f) * radius    // edges wrap forward
                              - vertCurve * v * v               // top/bottom hug slope
                              - 0.018f * Mathf.Max(0f, v);      // top follows hump/tail rise
                    verts[j * (SX + 1) + i] = new Vector3(x, v * height * 0.5f, z);
                    uvs[j * (SX + 1) + i] = new Vector2(i / (float)SX, j / (float)SY);
                }
            }
            var tris = new int[SX * SY * 6];
            int t = 0;
            for (int j = 0; j < SY; j++) for (int i = 0; i < SX; i++)
            {
                int a = j * (SX + 1) + i, b = a + 1, c = a + SX + 1, d = c + 1;
                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = b; tris[t++] = c; tris[t++] = d;
            }
            var mesh = new Mesh { name = name + "Mesh" };
            mesh.vertices = verts; mesh.uv = uvs; mesh.triangles = tris;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var tex = plateTex != null ? plateTex : PlateTexture();
            // Sprites/Default unlit: Standard cutout variant rendered
            // invisible in WebGL (plates missing in captures). Alpha
            // in texture gives rounded corners; readable from chase cam.
            var m = new Material(Shader.Find("Sprites/Default"));
            m.mainTexture = tex; m.color = Color.white;
            m.renderQueue = 3000;
            _plateMats.Add(m);
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        static void AddBackPlate(Transform riderRoot) { AddBackPlate(riderRoot, GarageConfig.Number, GarageConfig.LiveryColor); }
        static void AddBackPlate(Transform riderRoot, int number, Color bandCol)
        {
            var anchor = FindDeep(riderRoot, "back_plate");
            if (anchor == null) anchor = FindDeep(riderRoot, "torso");
            if (anchor == null) return;
            var rend = anchor.GetComponentInChildren<Renderer>(true);
            Bounds b = rend != null ? rend.bounds : new Bounds(anchor.position, Vector3.one * 0.3f);
            // Proportional suit number (was 0.32 m box dominating the
            // back): ~0.21 m wide, curved patch 6 mm off the suit.
            float w = Mathf.Clamp(b.size.x * 0.95f, 0.20f, 0.24f);
            var plate = CurvedPatch("BackPlate27", w, w * 0.92f,
                52f, 0.028f, 0.82f, 0.94f, PlateTexture(number, bandCol));
            // parent to anchor's parent (upper pivot after RiderPose
            // regroup) so hang-off carries the number with the torso.
            Transform parent = anchor.parent != null ? anchor.parent : riderRoot;
            plate.transform.SetParent(parent, false);
            // LOCAL space (was world pos/rot: plate ended up edge-on /
            // inside the torso whenever heading != 0, invisible from
            // chase cam). Bike local forward = +Z, rear = -Z.
            Vector3 cLocal = parent.InverseTransformPoint(b.center);
            Vector3 rearLocal = parent.InverseTransformPoint(
                new Vector3(b.center.x, b.center.y, b.min.z));
            float rearZ = Mathf.Min(cLocal.z, rearLocal.z);
            plate.transform.localPosition = new Vector3(
                cLocal.x, cLocal.y + 0.05f, rearZ - 0.14f); // proud of new tapered torso
            plate.transform.localRotation = Quaternion.Euler(-14f, 180f, 0f);
            float ps = Mathf.Max(0.01f, parent.lossyScale.x);
            plate.transform.localScale = Vector3.one / ps; // exact metres despite rider scale
            Debug.Log("[ApexLean] BackPlate27 curved w=" + w.ToString("0.000")
                + "m gap=22mm-centre/edges-wrap-in wrap=52deg");
        }

        /// Stage C garage: live repaint player livery/suit/helmet/
        /// number plates without rebuilding the bike.
        public static void ApplyGarage(Transform lean, GameObject bike, GameObject rider)
        {
            GarageConfig.Load();
            var liveryM = Mat(GarageConfig.LiveryColor, 0.42f, 0.10f);
            var suitM = SuitMat(GarageConfig.SuitColor);
            var helmetM = Mat(GarageConfig.HelmetColor, 0.65f, 0.08f);
            Transform rr = rider.transform;
            foreach (string s in new[] { "shoulder_padL", "shoulder_padR",
                "thighL_mesh", "thighR_mesh",
                "upperArmL_mesh", "upperArmR_mesh",
                "torso", "speed_hump", "back_plate", "chest_protector",
                "gloveL", "gloveR" })
                Paint(rr, s, suitM);
            foreach (string s in new[] { "boot_cuffL", "boot_cuffR" })
                Paint(rr, s, liveryM);
            Paint(rr, "helmet", helmetM);
            Paint(rr, "helmet_spoiler", liveryM);
            Paint(rr, "helmet_stripe", liveryM);
            PaintContains(bike.transform, "livery", liveryM);
            PaintContains(bike.transform, "rim_", liveryM);
            PaintContains(bike.transform, "caliper", liveryM);
            PaintContains(lean, "TailWinglet", liveryM);
            var tex = PlateTexture();
            foreach (var m in _plateMats) if (m != null) m.mainTexture = tex;
            Debug.Log("[ApexLean] ApplyGarage number=" + GarageConfig.Number
                + " plates=" + _plateMats.Count);
        }

        static void AddBox(Transform parent, string name, Vector3 pos,
                           Quaternion rot, Vector3 scale, Material m)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name; Object.Destroy(b.GetComponent<Collider>());
            b.transform.SetParent(parent, false);
            b.transform.localPosition = pos; b.transform.localRotation = rot;
            b.transform.localScale = scale;
            b.GetComponent<Renderer>().sharedMaterial = m;
        }

        static void AddBikeDetail(Transform lean, Transform bike,
                                  Material accentM, Material whiteM)
        {
            // livery fairing + rim accent + bright discs + gold chain
            PaintContains(bike, "livery", accentM);
            PaintContains(bike, "rim_", accentM);
            PaintContains(bike, "brake_", Mat(new Color(0.78f, 0.80f, 0.84f), 0.55f, 0.06f));
            PaintContains(bike, "chain", Mat(new Color(0.82f, 0.60f, 0.20f), 0.50f, 0.06f));
            PaintContains(bike, "mechanics", Mat(new Color(0.38f, 0.40f, 0.46f), 0.45f, 0.04f));
            // Stage A rear readability: dark grippy tyre vs bright rim,
            // gold forks, red calipers, dark swingarm.
            PaintContains(bike, "tyre", Mat(new Color(0.10f, 0.10f, 0.11f), 0.30f, 0.03f)); // matte w/ sheen
            PaintContains(bike, "tire", Mat(new Color(0.10f, 0.10f, 0.11f), 0.30f, 0.03f));
            PaintContains(bike, "fork", Mat(new Color(0.85f, 0.63f, 0.22f), 0.55f, 0.06f));
            PaintContains(bike, "caliper", accentM);
            PaintContains(bike, "swingarm", Mat(new Color(0.14f, 0.15f, 0.18f), 0.5f, 0.03f));
            // seat pad + tail winglets + gold rear sprocket + chain run
            AddBox(lean, "SeatPad", new Vector3(0f, 0.86f, -0.62f),
                Quaternion.Euler(-10f, 0f, 0f), new Vector3(0.20f, 0.035f, 0.42f),
                Mat(new Color(0.05f, 0.05f, 0.07f), 0.25f, 0.02f));
            for (int s = -1; s <= 1; s += 2)
                AddBox(lean, "TailWinglet" + s, new Vector3(s * 0.155f, 0.80f, -0.84f),
                    Quaternion.Euler(-18f, s * 10f, s * 14f), new Vector3(0.12f, 0.016f, 0.11f), accentM);
            var sprocket = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            sprocket.name = "RearSprocket"; Object.Destroy(sprocket.GetComponent<Collider>());
            sprocket.transform.SetParent(lean, false);
            sprocket.transform.localPosition = new Vector3(-0.10f, 0.34f, -0.72f);
            sprocket.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            sprocket.transform.localScale = new Vector3(0.24f, 0.016f, 0.24f);
            sprocket.GetComponent<Renderer>().sharedMaterial =
                Mat(new Color(0.85f, 0.62f, 0.18f), 0.8f, 0.06f);
            AddBox(lean, "ChainRun", new Vector3(-0.10f, 0.40f, -0.38f),
                Quaternion.Euler(4f, 0f, 0f), new Vector3(0.03f, 0.035f, 0.62f),
                Mat(new Color(0.75f, 0.55f, 0.16f), 0.7f, 0.05f));
            // exhaust can: metallic cylinder right-rear, angled up
            var ex = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ex.name = "ExhaustCan";
            Object.Destroy(ex.GetComponent<Collider>());
            ex.transform.SetParent(lean, false);
            ex.transform.localPosition = new Vector3(0.24f, 0.52f, -0.72f);
            ex.transform.localRotation = Quaternion.Euler(78f, 0f, 0f);
            ex.transform.localScale = new Vector3(0.085f, 0.26f, 0.085f);
            ex.GetComponent<Renderer>().sharedMaterial =
                Mat(new Color(0.68f, 0.70f, 0.74f), 0.60f, 0.05f); // brushed metal can
            var tip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tip.name = "ExhaustTip";
            Object.Destroy(tip.GetComponent<Collider>());
            tip.transform.SetParent(lean, false);
            tip.transform.localPosition = new Vector3(0.24f, 0.585f, -1.00f);
            tip.transform.localRotation = Quaternion.Euler(78f, 0f, 0f);
            tip.transform.localScale = new Vector3(0.085f, 0.05f, 0.085f);
            tip.GetComponent<Renderer>().sharedMaterial =
                Mat(new Color(0.05f, 0.05f, 0.06f), 0.6f, 0f);

            // aero package (bright, readable from chase cam):
            // front winglets, fairing blades, windscreen, belly pan,
            // rear hugger, bar ends, footpegs
            var carbonM = Mat(new Color(0.13f, 0.14f, 0.17f), 0.55f, 0.03f);
            for (int s = -1; s <= 1; s += 2)
            {
                AddBox(lean, "FrontWinglet" + s, new Vector3(s * 0.30f, 0.70f, 0.52f),
                    Quaternion.Euler(-8f, s * -14f, s * 18f), new Vector3(0.24f, 0.014f, 0.13f), accentM);
                AddBox(lean, "FairingBlade" + s, new Vector3(s * 0.235f, 0.58f, 0.18f),
                    Quaternion.Euler(6f, s * 8f, s * 24f), new Vector3(0.16f, 0.012f, 0.30f), whiteM);
                AddBox(lean, "BarEnd" + s, new Vector3(s * 0.31f, 0.98f, 0.30f),
                    Quaternion.Euler(0f, 0f, 90f), new Vector3(0.035f, 0.09f, 0.035f), carbonM);
                AddBox(lean, "Footpeg" + s, new Vector3(s * 0.24f, 0.42f, -0.18f),
                    Quaternion.identity, new Vector3(0.11f, 0.025f, 0.05f), carbonM);
            }
            AddBox(lean, "Windscreen", new Vector3(0f, 1.00f, 0.40f),
                Quaternion.Euler(-32f, 0f, 0f), new Vector3(0.30f, 0.26f, 0.012f),
                Mat(new Color(0.10f, 0.16f, 0.24f), 0.9f, 0.04f));
            AddBox(lean, "BellyPan", new Vector3(0f, 0.30f, 0.05f),
                Quaternion.Euler(4f, 0f, 0f), new Vector3(0.30f, 0.16f, 0.72f), carbonM);
            AddBox(lean, "RearHugger", new Vector3(0f, 0.62f, -0.70f),
                Quaternion.Euler(24f, 0f, 0f), new Vector3(0.20f, 0.014f, 0.34f), accentM);
            // lanjut2 detail: radiator core, frame spars, engine cases,
            // brake disc rings, tail stripe — readable at chase distance
            AddBox(lean, "Radiator", new Vector3(0f, 0.55f, 0.34f),
                Quaternion.Euler(14f, 0f, 0f), new Vector3(0.30f, 0.30f, 0.035f),
                Mat(new Color(0.22f, 0.24f, 0.28f), 0.35f, 0.03f));
            for (int s = -1; s <= 1; s += 2)
            {
                AddBox(lean, "FrameSpar" + s, new Vector3(s * 0.13f, 0.66f, 0.02f),
                    Quaternion.Euler(-6f, 0f, s * 8f), new Vector3(0.045f, 0.10f, 0.52f),
                    Mat(new Color(0.55f, 0.58f, 0.62f), 0.65f, 0.04f));
                AddBox(lean, "EngineCase" + s, new Vector3(s * 0.16f, 0.40f, -0.08f),
                    Quaternion.identity, new Vector3(0.05f, 0.22f, 0.34f),
                    Mat(new Color(0.36f, 0.38f, 0.42f), 0.55f, 0.04f));
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                disc.name = "BrakeDisc" + s;
                Object.Destroy(disc.GetComponent<Collider>());
                disc.transform.SetParent(lean, false);
                disc.transform.localPosition = new Vector3(s * 0.075f, 0.31f, 0.74f);
                disc.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                disc.transform.localScale = new Vector3(0.30f, 0.012f, 0.30f);
                disc.GetComponent<Renderer>().sharedMaterial =
                    Mat(new Color(0.78f, 0.80f, 0.84f), 0.75f, 0.05f);
            }
            AddBox(lean, "TailStripe", new Vector3(0f, 0.925f, -0.72f),
                Quaternion.Euler(-16f, 0f, 0f), new Vector3(0.07f, 0.012f, 0.40f), whiteM);

            // tail number: curved patch hugging the tail fairing
            // (edges wrap around the tail sides, top follows its rise),
            // proportional 0.155 m, not a flat floating box.
            var tail = CurvedPatch("TailPlate27", 0.155f, 0.145f,
                58f, 0.020f, 0.78f, 0.88f);
            tail.transform.SetParent(lean, false);
            tail.transform.localPosition = new Vector3(0f, 0.88f, -0.96f);
            tail.transform.localRotation = Quaternion.Euler(-28f, 180f, 0f);
            Debug.Log("[ApexLean] TailPlate27 curved w=0.155m wrap=58deg");
        }
    }
}
