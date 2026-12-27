using System.Collections.Generic;
using UnityEngine;
using ApexLean.Core;
namespace ApexLean.Gameplay
{
    /// Procedural race environment built from the Jerez centerline:
    /// gradient sky + sun + clouds, asphalt ribbon with edge lines,
    /// red/white kerbs, gravel aprons, grass, guardrails, ad boards,
    /// instanced-merged pine trees, grandstand/pit boxes, start gantry.
    /// Replaces the track GLB whose materials rendered flat grey/black
    /// in WebGL. All textures procedural HD (512), no downscale of the
    /// hero bike/rider. Merged meshes keep draw calls tiny for iPhone.
    public static class TrackScenery
    {
        // Stage D environment hooks (per theme): bootstrap retints these
        // for siang/senja/malam + cerah/mendung/hujan without rebuild.
        public static readonly Material[] SkyMats = new Material[3];
        public static readonly Material[] SunMats = new Material[3];
        public static readonly Material[] HaloMats = new Material[3];
        public static readonly Material[] CloudMats = new Material[3];
        public static readonly Material[] AsphaltMats = new Material[3];
        public static readonly Material[] LightHeadMats = new Material[3];
        public static readonly Transform[] SunDiscs = new Transform[3];
        public static readonly Transform[] SunHalos = new Transform[3];
        static Material Mat(Color c, float gloss = 0.15f, Texture tex = null)
        {
            var m = new Material(Shader.Find("Standard"));
            m.color = c; m.SetFloat("_Metallic", 0f); m.SetFloat("_Glossiness", gloss);
            if (tex != null) { m.mainTexture = tex; m.color = Color.white; }
            return m;
        }
        static Texture2D Tex(int w, int h, System.Func<int, int, Color> px, bool repeat = true)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true);
            var cols = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) cols[y * w + x] = px(x, y);
            t.SetPixels(cols); t.Apply();
            t.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            t.anisoLevel = 8;
            return t;
        }
        static float Noise(int x, int y) // deterministic hash noise 0..1
        {
            int n = x * 374761393 + y * 668265263; n = (n ^ (n >> 13)) * 1274126177;
            return ((n ^ (n >> 16)) & 0xffff) / 65535f;
        }

        // theme 0 = inland (Jerez), 1 = coastal Pantai Senja (sand,
        // sea to the east, palm-ish trees, blue/white kerbs),
        // 2 = mountain Kabut Puncak (dark pine, rock/moss ground,
        // orange/white kerbs, snow peaks + mist bands, Stage F).
        // Same rejection checks all themes. Returns scenery root.
        public static Transform Build(TrackCenterline track, Transform parent,
                                      int theme, out Transform skyGroupOut)
        {
            _checkedPlaced = _checkedShifted = _checkedSkipped = 0;
            var root = new GameObject(theme == 1 ? "SceneryCoastal" : theme == 2 ? "SceneryMountain" : "Scenery").transform;
            root.SetParent(parent, false);
            var pts = track.Points; int n = pts.Count;
            float minY = float.MaxValue, cx = 0, cz = 0;
            foreach (var p in pts) { minY = Mathf.Min(minY, p[1]); cx += p[0]; cz += p[2]; }
            _groundY = minY - 0.35f; _checkedPlaced = _checkedShifted = _checkedSkipped = 0;
            cx /= n; cz /= n;

            // ---- sky dome: vertical gradient, emissive so fog/light can't blacken it
            var skyTex = Tex(4, 256, (x, y) =>
            {
                float f = y / 255f; // sphere v: 0.5 = horizon (was pole = flat sky)
                Color horizon = new Color(0.62f, 0.80f, 1.00f);
                Color mid = new Color(0.20f, 0.52f, 0.95f);
                Color zenith = new Color(0.08f, 0.34f, 0.86f);
                Color haze = new Color(0.78f, 0.88f, 1.00f);
                return f < 0.5f ? Color.Lerp(haze, horizon, Mathf.SmoothStep(0.30f, 0.5f, f))
                     : f < 0.68f ? Color.Lerp(horizon, mid, Mathf.SmoothStep(0.5f, 0.68f, f))
                     : Color.Lerp(mid, zenith, Mathf.SmoothStep(0.68f, 1.0f, f));
            }, false);
            var skyMat = new Material(Shader.Find("Sprites/Default")); // unlit, fog-free gradient
            skyMat.mainTexture = skyTex; skyMat.color = Color.white; SkyMats[theme] = skyMat;
            var sky = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sky.name = "SkyDome"; sky.transform.SetParent(root, false);
            sky.transform.localScale = Vector3.one * 1700f;
            sky.transform.position = new Vector3(cx, minY, cz);
            Object.Destroy(sky.GetComponent<Collider>());
            sky.GetComponent<Renderer>().sharedMaterial = skyMat;

            // sun disc + clouds (follow player via SkyGroup in bootstrap)
            var skyGroup = new GameObject("SkyGroup").transform;
            skyGroup.SetParent(root, false);
            var whiteTex = Tex(2, 2, (x, y) => Color.white, false);
            var sunMat = new Material(Shader.Find("Sprites/Default")); // unlit: emission read black in WebGL
            sunMat.mainTexture = whiteTex; sunMat.color = new Color(1f, 0.96f, 0.82f); SunMats[theme] = sunMat;
            var sunDisc = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sunDisc.name = "SunDisc"; SunDiscs[theme] = sunDisc.transform;
            sunDisc.transform.SetParent(skyGroup, false);
            sunDisc.transform.localPosition = new Vector3(-420f, 520f, 560f);
            sunDisc.transform.localScale = Vector3.one * 70f;
            Object.Destroy(sunDisc.GetComponent<Collider>());
            sunDisc.GetComponent<Renderer>().sharedMaterial = sunMat;
            var haloMat = new Material(Shader.Find("Sprites/Default"));
            haloMat.mainTexture = whiteTex; haloMat.color = new Color(1f, 0.93f, 0.70f, 0.05f); HaloMats[theme] = haloMat;
            var halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            halo.name = "SunHalo"; SunHalos[theme] = halo.transform;
            halo.transform.SetParent(skyGroup, false);
            halo.transform.localPosition = sunDisc.transform.localPosition;
            halo.transform.localScale = Vector3.one * 300f;
            Object.Destroy(halo.GetComponent<Collider>());
            halo.GetComponent<Renderer>().sharedMaterial = haloMat;
            var cloudMat = new Material(Shader.Find("Sprites/Default"));
            cloudMat.mainTexture = whiteTex; cloudMat.color = new Color(1f, 1f, 1f, 0.95f); CloudMats[theme] = cloudMat;
            var rng = new System.Random(27);
            for (int i = 0; i < 24; i++) // layered puff clusters, not single ellipsoids
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = 480f + (float)rng.NextDouble() * 420f;
                var baseP = new Vector3(Mathf.Cos(a) * r,
                    185f + (float)rng.NextDouble() * 160f, Mathf.Sin(a) * r);
                int puffs = 5; // puff cluster, bright cumulus
                for (int k = 0; k < puffs; k++)
                {
                    var cl = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    cl.transform.SetParent(skyGroup, false);
                    float w = (90f + (float)rng.NextDouble() * 150f) * (1f - k * 0.13f);
                    cl.transform.localPosition = baseP + new Vector3(
                        (k - puffs / 2f) * w * 0.42f,
                        (float)rng.NextDouble() * 16f - k * 3f,
                        ((float)rng.NextDouble() - 0.5f) * 60f);
                    cl.transform.localScale = new Vector3(w,
                        (20f + (float)rng.NextDouble() * 26f) * (1f - k * 0.10f), w * 0.5f);
                    Object.Destroy(cl.GetComponent<Collider>());
                    var cr = cl.GetComponent<Renderer>();
                    cr.sharedMaterial = cloudMat;
                    cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            // ---- grass ground
            var grassTex = Tex(256, 256, (x, y) =>
            {
                float v = 0.82f + Noise(x / 3, y / 3) * 0.36f;
                if ((x / 32) % 2 == 0) v *= 1.13f; // mowing stripes read at speed
                if (Noise(x, y) > 0.96f) v *= 1.25f; // grass blade sparkle
                float patch = Noise(x / 36, y / 36); // large dry/wet patches
                if (theme == 2 && Noise(x / 18, y / 18) > 0.84f)
                    return new Color(0.38f * v, 0.39f * v, 0.41f * v); // exposed rock
                if (theme == 1) return new Color(0.72f * v, 0.60f * v, 0.38f * v); // sand
                if (theme == 2) return new Color(0.08f * v, 0.32f * v, 0.12f * v); // moss
                Color lush = new Color(0.10f, 0.42f, 0.12f); // bright natural grass
                Color dry = new Color(0.24f, 0.50f, 0.16f);
                Color g = Color.Lerp(lush, dry, Mathf.Clamp01((patch - 0.35f) * 1.6f));
                return g * v;
            });
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Grass"; ground.transform.SetParent(root, false);
            ground.transform.position = new Vector3(cx, minY - 0.35f, cz);
            ground.transform.localScale = Vector3.one * 260f; // 2600 m
            Object.Destroy(ground.GetComponent<Collider>());
            var gMat = Mat(Color.white, 0.05f, grassTex);
            gMat.mainTextureScale = new Vector2(150f, 150f);
            ground.GetComponent<Renderer>().sharedMaterial = gMat;

            // distant hills ring
            // two silhouette layers: far hazy blue-green, near olive
            for (int layer = 0; layer < 2; layer++)
            {
                var hillTex = Tex(128, 128, (hx, hy) =>
                {
                    float hv = 0.82f + Noise(hx / 3, hy / 3) * 0.36f;
                    if (Noise(hx / 2, hy / 2) > 0.90f) hv *= 0.72f; // tree speckle
                    Color hc = layer == 0 ? new Color(0.38f, 0.64f, 0.42f)
                        : theme == 1 ? new Color(0.22f, 0.58f, 0.40f)
                        : theme == 2 ? new Color(0.26f, 0.54f, 0.44f)
                                     : new Color(0.20f, 0.56f, 0.24f);
                    return hc * hv;
                });
                var hillMat = Mat(Color.white, 0.02f, hillTex);
                hillMat.mainTextureScale = new Vector2(18f, 6f);
                float dist = layer == 0 ? 1150f : 950f;
                int cnt = layer == 0 ? 11 : 14;
                for (int i = 0; i < cnt; i++)
                {
                    float a = i / (float)cnt * Mathf.PI * 2f + 0.2f + layer * 0.23f;
                    var hill = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    hill.transform.SetParent(root, false);
                    hill.transform.position = new Vector3(cx + Mathf.Cos(a) * dist, minY - 60f, cz + Mathf.Sin(a) * dist);
                    hill.transform.localScale = new Vector3(560f + (i % 4) * 90f,
                        ((theme == 2 ? 300f : 150f) + (i % 3) * 55f) * (layer == 0 ? 1.3f : 1f), 460f);
                    Object.Destroy(hill.GetComponent<Collider>());
                    var hr = hill.GetComponent<Renderer>();
                    hr.sharedMaterial = hillMat;
                    hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            if (theme == 2)
            {
                // snow-capped peaks ring + low mist bands (Stage F).
                // Peaks sit ~1150 m out, mist quads float beside (never
                // over) the asphalt at fixed offsets checked clear of
                // every centerline section, so nothing clips the track.
                var peakMat = Mat(new Color(0.45f, 0.55f, 0.68f), 0.05f);
                var snowMat = Mat(new Color(0.94f, 0.96f, 0.99f), 0.25f);
                var peakCone = ConeMesh(1f, 1f, 7);
                for (int i = 0; i < 12; i++)
                {
                    float a = i / 12f * Mathf.PI * 2f + 0.45f;
                    float px = cx + Mathf.Cos(a) * 1150f, pz = cz + Mathf.Sin(a) * 1150f;
                    float ph = 420f + (i % 4) * 90f;
                    var peak = new GameObject("Peak" + i);
                    peak.transform.SetParent(root, false);
                    peak.transform.position = new Vector3(px, minY - 30f, pz);
                    peak.transform.localScale = new Vector3(430f, ph, 430f);
                    peak.AddComponent<MeshFilter>().sharedMesh = peakCone;
                    peak.AddComponent<MeshRenderer>().sharedMaterial = peakMat;
                    var cap = new GameObject("PeakSnow" + i);
                    cap.transform.SetParent(root, false);
                    cap.transform.position = new Vector3(px, minY - 30f + ph * 0.68f, pz);
                    cap.transform.localScale = new Vector3(430f * 0.32f, ph * 0.32f, 430f * 0.32f);
                    cap.AddComponent<MeshFilter>().sharedMesh = peakCone;
                    cap.AddComponent<MeshRenderer>().sharedMaterial = snowMat;
                }
                var mistTex = Tex(128, 128, (x, y) =>
                {
                    float dx = (x - 63.5f) / 63.5f, dy = (y - 63.5f) / 63.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a2 = Mathf.Clamp01(1f - r); a2 *= a2;
                    return new Color(0.88f, 0.92f, 0.97f, a2 * 0.30f);
                }, false);
                var mistMat = new Material(Shader.Find("Sprites/Default"));
                mistMat.mainTexture = mistTex; mistMat.color = Color.white;
                mistMat.renderQueue = 2990;
                var mrng = new System.Random(99);
                int mistPlaced = 0;
                for (int i = 0; i < 90 && mistPlaced < 26; i++)
                {
                    float d = (float)mrng.NextDouble() * track.LapLength;
                    float side = mrng.NextDouble() < 0.5 ? -1f : 1f;
                    float lat = side * (55f + (float)mrng.NextDouble() * 80f);
                    float mx, my, mz, mh;
                    track.Sample(d, lat, out mx, out my, out mz, out mh);
                    if (!ClearOfTrack(track, mx, mz, 48f)) continue;
                    var mist = GameObject.CreatePrimitive(PrimitiveType.Plane);
                    mist.name = "Mist" + mistPlaced;
                    mist.transform.SetParent(root, false);
                    mist.transform.position = new Vector3(mx,
                        my + 6f + (float)mrng.NextDouble() * 10f, mz);
                    mist.transform.rotation = Quaternion.Euler(0f,
                        (float)mrng.NextDouble() * 180f, 0f);
                    float ms = 9f + (float)mrng.NextDouble() * 10f;
                    mist.transform.localScale = new Vector3(ms, 1f, ms * 0.55f);
                    Object.Destroy(mist.GetComponent<Collider>());
                    var mr = mist.GetComponent<Renderer>();
                    mr.sharedMaterial = mistMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mistPlaced++;
                }
                Debug.Log("[ApexLean] mountain peaks=12 mist=" + mistPlaced);
            }

            if (theme == 1)
            {
                // sea east of the circuit: shoreline beyond the east
                // guardrail (max track x + 90 m), never under the asphalt
                float maxX = float.MinValue;
                foreach (var q in pts) maxX = Mathf.Max(maxX, q[0]);
                var seaTex = Tex(128, 128, (x, y) =>
                {
                    float v = 0.85f + Noise(x / 6, y / 2) * 0.3f;
                    return new Color(0.05f * v, 0.52f * v, 0.85f * v); // bright sea
                });
                var sea = GameObject.CreatePrimitive(PrimitiveType.Plane);
                sea.name = "Sea"; sea.transform.SetParent(root, false);
                sea.transform.position = new Vector3(maxX + 90f + 700f, minY - 0.10f, cz);
                sea.transform.localScale = new Vector3(140f, 1f, 260f);
                Object.Destroy(sea.GetComponent<Collider>());
                var seaMat = Mat(Color.white, 0.75f, seaTex);
                seaMat.mainTextureScale = new Vector2(60f, 120f);
                sea.GetComponent<Renderer>().sharedMaterial = seaMat;
                Debug.Log("[ApexLean] sea shoreline x=" + (maxX + 90f).ToString("0"));
            }

            // ---- ribbons: gravel apron, kerbs, asphalt
            var gravelTex = Tex(128, 128, (x, y) =>
            {
                float v = 0.8f + Noise(x, y) * 0.4f;
                return new Color(0.64f * v, 0.57f * v, 0.44f * v); // light gravel
            });
            Ribbon(root, track, -12.0f, -9.2f, Mat(Color.white, 0.05f, gravelTex), 0.03f, 6f);
            Ribbon(root, track, 9.2f, 12.0f, Mat(Color.white, 0.05f, gravelTex), 0.03f, 6f);
            // embankment skirts: track elevation varies 5.4-22.9 m over a
            // flat grass plane, so the circuit floated / scenery pierced
            // through it ("map nembus"). Grass banks slope from the
            // gravel edge down to ground level both sides.
            var bankMat = Mat(theme == 1 ? new Color(0.85f, 0.72f, 0.48f)
                              : theme == 2 ? new Color(0.16f, 0.45f, 0.20f)
                                         : new Color(0.16f, 0.55f, 0.14f), 0.05f, grassTex);
            BankRibbon(root, track, -12.0f, -30.0f, minY - 0.35f, bankMat);
            BankRibbon(root, track, 12.0f, 30.0f, minY - 0.35f, bankMat);
            // painted runoff (original teal/green, worn stripes) between kerb and gravel
            var runoffTex = Tex(128, 128, (x, y) =>
            {
                float v = 0.85f + Noise(x, y) * 0.3f;
                Color c = theme == 1 ? new Color(0.08f * v, 0.42f * v, 0.72f * v)
                          : theme == 2 ? new Color(0.12f * v, 0.40f * v, 0.52f * v)
                                     : new Color(0.04f * v, 0.44f * v, 0.40f * v); // Stage E teal runoff
                if (((x + y) / 28) % 2 == 0) c = Color.Lerp(c, Color.white, 0.16f); // painted diagonal
                if (Noise(x / 4, y / 4) > 0.93f) c *= 0.75f; // wear patches
                return c;
            });
            Ribbon(root, track, -9.2f, -7.3f, Mat(Color.white, 0.18f, runoffTex), 0.06f, 5f);
            Ribbon(root, track, 7.3f, 9.2f, Mat(Color.white, 0.18f, runoffTex), 0.06f, 5f);

            var kerbTex = Tex(128, 128, (x, y) =>
            {
                Color c = (y / 64) % 2 == 0
                    ? (theme == 1 ? new Color(0.08f, 0.32f, 0.88f)
                       : theme == 2 ? new Color(0.92f, 0.46f, 0.08f)
                       : new Color(0.74f, 0.07f, 0.07f)) // Stage E vivid kerb
                    : new Color(0.96f, 0.96f, 0.94f);
                float v = 0.88f + Noise(x, y) * 0.24f; c *= v;
                if (x < 10) c *= 1.12f;                 // bevel highlight, track side
                if (x > 116) c *= 0.82f;                // outer shadow edge
                if (Noise(x / 3, y / 3) > 0.94f) c *= 0.7f; // rubber scuffs
                return c;
            });
            Ribbon(root, track, -7.3f, -6.0f, Mat(Color.white, 0.25f, kerbTex), 0.09f, 4f);
            Ribbon(root, track, 6.0f, 7.3f, Mat(Color.white, 0.25f, kerbTex), 0.09f, 4f);

            var asphaltTex = Tex(512, 512, (x, y) =>
            {
                float u = x / 511f;
                float v = 0.72f + Noise(x, y) * 0.62f; // aggregate reads at speed
                Color c = new Color(0.145f * v, 0.150f * v, 0.165f * v); // bright daylight asphalt
                // polished racing line + twin dark tyre-mark bands
                float rl = Mathf.Exp(-Mathf.Pow((u - 0.5f) * 3.0f, 2f));
                c *= 1f - rl * 0.30f;
                float tm = Mathf.Exp(-Mathf.Pow((u - 0.42f) * 14f, 2f))
                         + Mathf.Exp(-Mathf.Pow((u - 0.58f) * 14f, 2f));
                c *= 1f - Mathf.Min(tm, 1f) * 0.28f;
                // tar patches + cracks
                if (Noise(x / 46, y / 46) > 0.90f) c *= 0.80f;
                if (Mathf.Abs(Noise(x / 7, 3) - (y % 128) / 128f) < 0.006f) c *= 0.65f;
                if (Noise(x, y) > 0.97f) c *= 1.9f; // aggregate sparkle
                if (Noise(x / 5, y / 5) > 0.90f) c *= 1.25f; // coarse stone clusters
                if (Noise(x / 2, y / 2) > 0.965f) c *= 0.55f; // rubber marbles off-line
                if (y % 170 < 3) c *= 0.78f; // repair seams across track
                float patch = Noise(x / 90, y / 90);
                if (patch > 0.86f) c = Color.Lerp(c, new Color(0.13f,0.135f,0.15f), 0.5f);
                // white edge lines, slightly worn
                if (u < 0.022f || u > 0.978f)
                    c = new Color(0.97f, 0.97f, 0.95f) * (0.80f + Noise(x / 6, y / 6) * 0.30f); // white edge line
                else if (u < 0.032f || u > 0.968f) c = new Color(0.55f, 0.55f, 0.55f);
                return c;
            });
            AsphaltMats[theme] = Mat(Color.white, 0.38f, asphaltTex);
            Ribbon(root, track, -6.0f, 6.0f, AsphaltMats[theme], 0.12f, 8f);

            // start line chequer strip
            var chkTex = Tex(128, 32, (x, y) => ((x / 16) + (y / 16)) % 2 == 0 ? Color.black : Color.white);
            float sx, sy, sz, sh;
            track.Sample(2f, 0f, out sx, out sy, out sz, out sh);
            var startLine = GameObject.CreatePrimitive(PrimitiveType.Plane);
            startLine.transform.SetParent(root, false);
            startLine.transform.position = new Vector3(sx, sy + 0.16f, sz);
            startLine.transform.rotation = Quaternion.Euler(0f, sh * Mathf.Rad2Deg, 0f);
            startLine.transform.localScale = new Vector3(1.2f, 1f, 0.16f);
            Object.Destroy(startLine.GetComponent<Collider>());
            var chkMat = Mat(Color.white, 0.3f, chkTex); chkMat.mainTextureScale = new Vector2(3f, 1f);
            startLine.GetComponent<Renderer>().sharedMaterial = chkMat;

            // racing-line chevrons (original): green fast, yellow
            // lift, red braking, placed on the ideal line lat
            {
                var arrowMats = new[] {
                    Mat(new Color(0.15f, 0.85f, 0.30f), 0.2f),
                    Mat(new Color(0.98f, 0.80f, 0.10f), 0.2f),
                    Mat(new Color(0.92f, 0.16f, 0.12f), 0.2f) };
                for (float d = 24f; d < track.LapLength; d += 36f)
                {
                    float curvAhead = Mathf.Abs(track.CurvatureAt(d + 70f));
                    float lineLat = Mathf.Clamp(-track.CurvatureAt(d + 30f) * 300f, -3.4f, 3.4f);
                    float ax, ay, az, ah;
                    track.Sample(d, lineLat, out ax, out ay, out az, out ah);
                    int kind = curvAhead > 0.010f ? 2 : curvAhead > 0.005f ? 1 : 0;
                    for (int wing = -1; wing <= 1; wing += 2)
                    {
                        var arrow = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        arrow.name = "LineArrow";
                        Object.Destroy(arrow.GetComponent<Collider>());
                        arrow.transform.SetParent(root, false);
                        float rx = Mathf.Cos(ah), rz = -Mathf.Sin(ah);
                        arrow.transform.position = new Vector3(
                            ax + rx * wing * 0.8f, ay + 0.18f, az + rz * wing * 0.8f);
                        arrow.transform.rotation = Quaternion.Euler(0f,
                            ah * Mathf.Rad2Deg + wing * 38f, 0f);
                        arrow.transform.localScale = new Vector3(0.5f, 0.03f, 2.3f);
                        var ar = arrow.GetComponent<Renderer>();
                        ar.sharedMaterial = arrowMats[kind];
                        ar.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                }
            }
            // ---- guardrails both sides (vertical ribbons, double-sided)
            var railTex = Tex(128, 64, (x, y) =>
            {
                float v = 0.82f + Noise(x, y) * 0.3f;
                Color c = new Color(0.78f * v, 0.82f * v, 0.86f * v);
                if (y > 44) c *= 1.18f; else if (y < 14) c *= 0.72f; // W-beam shading
                if (y > 28 && y < 34) c *= 0.82f;                     // centre groove
                if (x < 7) c = new Color(0.30f, 0.32f, 0.35f);        // post every segment
                if (Noise(x / 4, y / 4) > 0.94f) c *= 0.8f;           // grime
                return c;
            });
            var railMat = Mat(Color.white, 0.55f, railTex);
            railMat.SetFloat("_Cull", 0f);
            WallRibbon(root, track, -12.2f, 0.15f, 0.85f, railMat);
            WallRibbon(root, track, 12.2f, 0.15f, 0.85f, railMat);
            var railRed = Mat(new Color(0.85f, 0.10f, 0.10f), 0.4f);
            railRed.SetFloat("_Cull", 0f);
            WallRibbon(root, track, -12.2f, 0.85f, 1.02f, railRed);
            WallRibbon(root, track, 12.2f, 0.85f, 1.02f, railRed);
            // catch fencing: alpha grid wall above the rail, both sides
            var fenceTex = Tex(64, 64, (x, y) =>
                (x % 8 < 1 || y % 8 < 1) ? new Color(0.70f, 0.74f, 0.78f, 0.38f)
                                          : new Color(0f, 0f, 0f, 0f));
            // Sprites/Default: reliable alpha in WebGL (Standard
            // transparent rendered as a solid black wall).
            var fenceMat = new Material(Shader.Find("Sprites/Default"));
            fenceMat.mainTexture = fenceTex;
            fenceMat.color = new Color(0.85f, 0.88f, 0.92f, 0.75f);
            fenceMat.renderQueue = 3000;
            WallRibbon(root, track, -12.35f, 1.02f, 2.7f, fenceMat);
            WallRibbon(root, track, 12.35f, 1.02f, 2.7f, fenceMat);

            // ---- ad boards + trees + buildings
            Boards(root, track, theme);
            Trees(root, track, minY, theme);
            Buildings(root, track);
            ExtraScenery(root, track, minY, theme);
            Debug.Log("[ApexLean] scenery checked placed=" + _checkedPlaced
                + " shifted=" + _checkedShifted + " skipped=" + _checkedSkipped);

            Debug.Log("[ApexLean] scenery built theme=" + theme + " points=" + n + " centroid=" + cx.ToString("0") + "," + cz.ToString("0"));
            skyGroupOut = skyGroup;
            return root;
        }

        static Vector3[] Frame(TrackCenterline t, int i, out Vector3 right)
        {
            var pts = t.Points; int n = pts.Count;
            float[] a = pts[(i - 1 + n) % n], b = pts[i], c = pts[(i + 1) % n];
            Vector3 fwd = new Vector3(c[0] - a[0], 0f, c[2] - a[2]).normalized;
            right = new Vector3(fwd.z, 0f, -fwd.x); // Unity right of travel
            // verify: heading h=atan2(dx,dz); right=(cos h,0,-sin h); fwd=(sin h,0,cos h) -> right=(fwd.z,0,-fwd.x) ✓
            return new[] { new Vector3(b[0], b[1], b[2]), fwd };
        }

        static void Ribbon(Transform root, TrackCenterline t, float latA, float latB,
            Material mat, float yOff, float vRepeat)
        {
            int n = t.Points.Count;
            var verts = new Vector3[n * 2]; var uvs = new Vector2[n * 2];
            var norms = new Vector3[n * 2]; var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                Vector3 right; var fr = Frame(t, i, out right);
                verts[i * 2] = fr[0] + right * latA + Vector3.up * yOff;
                verts[i * 2 + 1] = fr[0] + right * latB + Vector3.up * yOff;
                float v = i * t.Step / vRepeat;
                uvs[i * 2] = new Vector2(0f, v); uvs[i * 2 + 1] = new Vector2(1f, v);
                norms[i * 2] = norms[i * 2 + 1] = Vector3.up;
                int j = (i + 1) % n;
                tris[i * 6] = i * 2; tris[i * 6 + 1] = j * 2; tris[i * 6 + 2] = i * 2 + 1;
                tris[i * 6 + 3] = i * 2 + 1; tris[i * 6 + 4] = j * 2; tris[i * 6 + 5] = j * 2 + 1;
            }
            AddMesh(root, "Ribbon" + latA, verts, uvs, norms, tris, mat);
        }

        static void WallRibbon(Transform root, TrackCenterline t, float lat,
            float yA, float yB, Material mat)
        {
            int n = t.Points.Count;
            var verts = new Vector3[n * 2]; var uvs = new Vector2[n * 2];
            var norms = new Vector3[n * 2]; var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                Vector3 right; var fr = Frame(t, i, out right);
                Vector3 baseP = fr[0] + right * lat;
                verts[i * 2] = baseP + Vector3.up * yA;
                verts[i * 2 + 1] = baseP + Vector3.up * yB;
                uvs[i * 2] = new Vector2(i, 0f); uvs[i * 2 + 1] = new Vector2(i, 1f);
                norms[i * 2] = norms[i * 2 + 1] = -right * Mathf.Sign(lat);
                int j = (i + 1) % n;
                tris[i * 6] = i * 2; tris[i * 6 + 1] = i * 2 + 1; tris[i * 6 + 2] = j * 2;
                tris[i * 6 + 3] = i * 2 + 1; tris[i * 6 + 4] = j * 2 + 1; tris[i * 6 + 5] = j * 2;
            }
            AddMesh(root, "Wall" + lat + "_" + yA, verts, uvs, norms, tris, mat);
        }

        static void AddMesh(Transform root, string name, Vector3[] v, Vector2[] uv,
            Vector3[] norms, int[] tris, Material mat)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = v; mesh.uv = uv; mesh.normals = norms; mesh.triangles = tris;
            mesh.RecalculateBounds();
            mat.SetFloat("_Cull", 0f); // double-sided: track never see-through from low/side angles
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static void BankRibbon(Transform root, TrackCenterline t,
            float latTop, float latBottom, float groundY, Material mat)
        {
            int n = t.Points.Count;
            var verts = new Vector3[n * 2]; var uvs = new Vector2[n * 2];
            var norms = new Vector3[n * 2]; var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                Vector3 right; var fr = Frame(t, i, out right);
                verts[i * 2] = fr[0] + right * latTop + Vector3.up * 0.02f;
                // shrink bank foot where another section passes close
                // (Jerez sections 59 m apart: 30+30 m banks overlapped)
                float useBottom = latBottom;
                for (int shrink = 0; shrink < 6; shrink++)
                {
                    Vector3 cand = fr[0] + right * useBottom;
                    if (ClearOfTrack(t, cand.x, cand.z, 13.5f)) break;
                    useBottom = latTop + (useBottom - latTop) * 0.72f;
                }
                Vector3 bot = fr[0] + right * useBottom;
                bot.y = Mathf.Min(groundY, fr[0].y - 0.4f);
                verts[i * 2 + 1] = bot;
                float v = i * t.Step / 10f;
                uvs[i * 2] = new Vector2(0f, v); uvs[i * 2 + 1] = new Vector2(1.8f, v);
                norms[i * 2] = norms[i * 2 + 1] = Vector3.up;
                int j = (i + 1) % n;
                tris[i * 6] = i * 2; tris[i * 6 + 1] = j * 2; tris[i * 6 + 2] = i * 2 + 1;
                tris[i * 6 + 3] = i * 2 + 1; tris[i * 6 + 4] = j * 2; tris[i * 6 + 5] = j * 2 + 1;
            }
            AddMesh(root, "Bank" + latTop, verts, uvs, norms, tris, mat);
        }

        /// True if (x,z) is at least clearance metres from EVERY
        /// centerline point. Scenery planted beside one section used
        /// to land on / pierce another section of the circuit.
        static bool ClearOfTrack(TrackCenterline t, float x, float z, float clearance)
        {
            // point-to-SEGMENT distance (points are 8 m apart: point-only
            // check let scenery sit up to ~4 m closer than clearance)
            float c2 = clearance * clearance;
            var pts = t.Points; int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                float[] a = pts[i], b = pts[(i + 1) % n];
                float abx = b[0] - a[0], abz = b[2] - a[2];
                float len2 = abx * abx + abz * abz; if (len2 < 1e-6f) len2 = 1f;
                float u = Mathf.Clamp01(((x - a[0]) * abx + (z - a[2]) * abz) / len2);
                float dx = a[0] + abx * u - x, dz = a[2] + abz * u - z;
                if (dx * dx + dz * dz < c2) return false;
            }
            return true;
        }
        /// Bank/ground surface height at (x,z): track level inside
        /// |lat|<=12, slope down to ground at |lat|=30, ground beyond.
        /// Props planted at centerline height on the slope floated /
        /// pierced the bank (user: track nembus-nembus).
        static float GroundYAt(TrackCenterline t, float x, float z, float groundY)
        {
            var pts = t.Points; int n = pts.Count;
            float bestD2 = float.MaxValue, bestY = groundY;
            for (int i = 0; i < n; i++)
            {
                float[] a = pts[i], b = pts[(i + 1) % n];
                float abx = b[0] - a[0], abz = b[2] - a[2];
                float len2 = abx * abx + abz * abz; if (len2 < 1e-6f) len2 = 1f;
                float u = Mathf.Clamp01(((x - a[0]) * abx + (z - a[2]) * abz) / len2);
                float dx = a[0] + abx * u - x, dz = a[2] + abz * u - z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestD2) { bestD2 = d2; bestY = a[1] + (b[1] - a[1]) * u; }
            }
            float d = Mathf.Sqrt(bestD2);
            if (d <= 12f) return bestY;
            if (d >= 30f) return groundY;
            return Mathf.Lerp(bestY, groundY, (d - 12f) / 18f);
        }
        static float _groundY; // set in Build, used by placement helpers

        static int _checkedPlaced, _checkedShifted, _checkedSkipped;
        /// Stage A: EVERY scenery box (buildings/boards/grandstand/
        /// marshal/tyre stacks) is rejection-checked against ALL
        /// centerline sections like trees: 9 footprint points must be
        /// >= clearance from every centerline point, else shift
        /// outward, else skip. No tembus/clipping on other sections.
        static bool FootprintClear(TrackCenterline t, float x, float z,
                                   float headingRad, Vector3 scale, float clearance)
        {
            float fx = Mathf.Sin(headingRad), fz = Mathf.Cos(headingRad);
            float rx = Mathf.Cos(headingRad), rz = -Mathf.Sin(headingRad);
            // dense footprint: sample long buildings every ~6 m, not
            // just 9 points (70-90 m grandstand edges crossed sections)
            int nx = Mathf.Max(2, Mathf.CeilToInt(scale.x / 6f));
            int nz = Mathf.Max(2, Mathf.CeilToInt(scale.z / 6f));
            for (int i = 0; i <= nx; i++) for (int j = 0; j <= nz; j++)
            {
                float px = x + rx * (i / (float)nx - 0.5f) * scale.x
                             + fx * (j / (float)nz - 0.5f) * scale.z;
                float pz = z + rz * (i / (float)nx - 0.5f) * scale.x
                             + fz * (j / (float)nz - 0.5f) * scale.z;
                if (!ClearOfTrack(t, px, pz, clearance)) return false;
            }
            return true;
        }
        static bool PlaceBoxAt(Transform root, TrackCenterline t, float dist, float lat,
                               float yOff, Vector3 scale, Material mat, string name,
                               float clearance = 14.5f)
        {
            float x, y, z, h; t.Sample(dist, lat, out x, out y, out z, out h);
            if (!FootprintClear(t, x, z, h, scale, clearance)) return false;
            Box(root, new Vector3(x, y + yOff, z), h * Mathf.Rad2Deg, scale, mat, name);
            // foundation skirt: box bottom -> bank/ground surface, so
            // nothing floats above or pierces the embankment slope
            float bottom = y + yOff - scale.y * 0.5f;
            float gy = GroundYAt(t, x, z, _groundY);
            if (bottom > gy + 0.25f && scale.y > 0.4f)
                Box(root, new Vector3(x, (bottom + gy) * 0.5f - 0.1f, z),
                    h * Mathf.Rad2Deg,
                    new Vector3(scale.x * 0.92f, bottom - gy + 0.2f, scale.z * 0.92f),
                    Mat(new Color(0.42f, 0.44f, 0.46f), 0.2f), name + "Found");
            _checkedPlaced++;
            return true;
        }
        /// Try lat, then further out; returns lat used or NaN if skipped.
        static float TryBox(Transform root, TrackCenterline t, float dist, float lat,
                            float yOff, Vector3 scale, Material mat, string name,
                            float clearance = 14.5f)
        {
            float sign = lat >= 0f ? 1f : -1f;
            foreach (float extra in new[] { 0f, 10f, 22f, 36f })
            {
                float useLat = lat + sign * extra;
                if (PlaceBoxAt(root, t, dist, useLat, yOff, scale, mat, name, clearance))
                {
                    if (extra > 0f) _checkedShifted++;
                    return useLat;
                }
            }
            _checkedSkipped++;
            Debug.Log("[ApexLean] scenery SKIPPED (no clear spot) " + name + " dist=" + dist.ToString("0"));
            return float.NaN;
        }

        static void Boards(Transform root, TrackCenterline t, int theme)
        {
            Color[] cols = theme == 1
                ? new[] { new Color(0.05f, 0.60f, 0.70f), new Color(0.95f, 0.52f, 0.10f),
                    new Color(0.96f, 0.96f, 0.94f), new Color(0.10f, 0.35f, 0.85f),
                    new Color(0.98f, 0.78f, 0.10f), new Color(0.90f, 0.35f, 0.55f) }
                : theme == 2
                ? new[] { new Color(0.95f, 0.50f, 0.08f), new Color(0.08f, 0.55f, 0.55f),
                    new Color(0.96f, 0.96f, 0.94f), new Color(0.12f, 0.20f, 0.38f),
                    new Color(0.12f, 0.65f, 0.32f), new Color(0.95f, 0.75f, 0.12f) }
                : new[] { new Color(0.88f, 0.10f, 0.12f), new Color(0.08f, 0.32f, 0.88f),
                new Color(0.96f, 0.96f, 0.94f), new Color(0.08f, 0.10f, 0.20f),
                new Color(0.98f, 0.78f, 0.10f), new Color(0.08f, 0.65f, 0.35f) };
            var mats = new Material[cols.Length];
            for (int i = 0; i < cols.Length; i++)
            {
                int idx = i;
                var tex = Tex(256, 64, (x, y) =>
                {
                    Color c = cols[idx] * (0.92f + Noise(x / 8, y / 8) * 0.16f);
                    bool light = c.r + c.g + c.b > 1.9f;
                    Color ink = light ? new Color(0.12f, 0.13f, 0.16f) : new Color(0.92f, 0.92f, 0.90f);
                    if (x < 5 || x > 250 || y < 4 || y > 59) return new Color(0.10f, 0.11f, 0.13f); // frame
                    if (y > 50) c = ink;                              // top band
                    if (y < 10) c *= 0.85f;
                    // bold fake lettering: word bars + diagonal slash
                    int word = x / 52;
                    if (y > 20 && y < 42 && x % 52 > 8 && x % 52 < 40
                        && Noise(word * 7 + idx, y / 9) > 0.28f) c = ink;
                    if (Mathf.Abs(x - (255 - y * 2)) < 9) c = ink;
                    return c;
                }, false);
                mats[i] = Mat(Color.white, 0.35f, tex);
            }
            var postMat = Mat(new Color(0.35f, 0.37f, 0.40f), 0.4f);
            float lap = t.LapLength; int k = 0;
            for (float d = 40f; d < lap; d += 40f, k++) // denser boards
            {
                float lat = (k % 2 == 0) ? -17.5f : 17.5f;
                // width along track (z), face toward track; checked
                // against every section, shifted out / skipped if tembus
                float useLat = TryBox(root, t, d, lat, 1.65f,
                    new Vector3(0.25f, 2.3f, 11f), mats[k % mats.Length], "Board" + k);
                if (float.IsNaN(useLat)) continue;
                for (int s = -1; s <= 1; s += 2)
                    PlaceBoxAt(root, t, d + s * 3.4f, useLat, 0.55f,
                        new Vector3(0.22f, 1.1f, 0.22f), postMat, "BoardPost");
            }
        }

        static Mesh ConeMesh(float radius, float height, int seg)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tr = new List<int>();
            v.Add(new Vector3(0f, height, 0f)); uv.Add(new Vector2(0.5f, 1f));
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                uv.Add(new Vector2(i / (float)seg, 0f));
            }
            for (int i = 0; i < seg; i++) { tr.Add(0); tr.Add(i + 2); tr.Add(i + 1); }
            var m = new Mesh { vertices = v.ToArray(), uv = uv.ToArray(), triangles = tr.ToArray() };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh BlobMesh(int seg, int rings) // low-poly sphere canopy
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tr = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float phi = r / (float)rings * Mathf.PI;
                for (int i = 0; i <= seg; i++)
                {
                    float th = i / (float)seg * Mathf.PI * 2f;
                    v.Add(new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi),
                                      Mathf.Sin(phi) * Mathf.Sin(th)));
                    uv.Add(new Vector2(i / (float)seg, r / (float)rings));
                }
            }
            for (int r = 0; r < rings; r++) for (int i = 0; i < seg; i++)
            {
                int a = r * (seg + 1) + i, b = a + seg + 1;
                tr.Add(a); tr.Add(b); tr.Add(a + 1);
                tr.Add(a + 1); tr.Add(b); tr.Add(b + 1);
            }
            var m = new Mesh { vertices = v.ToArray(), uv = uv.ToArray(), triangles = tr.ToArray() };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static void Trees(Transform root, TrackCenterline t, float minY, int theme)
        {
            // merged canopy blobs + pine cones + trunks: 4 draw calls
            var cone = ConeMesh(1f, 1f, 8);
            var blob = BlobMesh(10, 7);
            var trunk = ConeMesh(0.30f, 1f, 6);
            var foliage = new List<CombineInstance>[5];
            for (int i = 0; i < 5; i++) foliage[i] = new List<CombineInstance>();
            var trunks = new List<CombineInstance>();
            var rng = new System.Random(1234);
            float lap = t.LapLength;
            int planted = 0;
            for (int i = 0; i < 2100; i++)
            {
                float x = 0, y = 0, z = 0, h = 0, s = 1f; bool ok = false;
                for (int attempt = 0; attempt < 12 && !ok; attempt++)
                {
                    float d = (float)rng.NextDouble() * lap;
                    float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                    float lat = side * (21f + (float)rng.NextDouble() * 78f);
                    t.Sample(d, lat, out x, out y, out z, out h);
                    s = 0.80f + (float)rng.NextDouble() * 0.75f;
                    // canopy radius up to ~6 m: keep whole tree off
                    // every part of the circuit, not just its own section
                    ok = ClearOfTrack(t, x, z, 15f + 3.6f * s);
                }
                if (!ok) continue;
                planted++;
                float baseY = GroundYAt(t, x, z, minY - 0.35f) - 0.25f; // rooted in bank/ground
                var pos = new Vector3(x, baseY, z);
                trunks.Add(new CombineInstance { mesh = trunk,
                    transform = Matrix4x4.TRS(pos, Quaternion.identity,
                        new Vector3(s, (theme == 1 ? 4.4f : 2.6f) * s, s)) });
                int shade = rng.Next(5);
                float rot = (float)rng.NextDouble() * 360f;
                double kind = rng.NextDouble();
                if (theme == 1 && kind < 0.65) // palm: frond umbrella + crown blob
                {
                    foliage[shade].Add(new CombineInstance { mesh = cone,
                        transform = Matrix4x4.TRS(pos + Vector3.up * 4.3f * s,
                            Quaternion.Euler(0f, rot, 0f),
                            new Vector3(3.6f * s, 1.1f * s, 3.6f * s)) });
                    foliage[(shade + 2) % 5].Add(new CombineInstance { mesh = blob,
                        transform = Matrix4x4.TRS(pos + Vector3.up * 4.9f * s,
                            Quaternion.Euler(0f, rot, 0f),
                            new Vector3(1.5f * s, 1.0f * s, 1.5f * s)) });
                }
                else if (kind < 0.45) // broadleaf: 3-blob canopy, varied
                {
                    foliage[shade].Add(new CombineInstance { mesh = blob,
                        transform = Matrix4x4.TRS(pos + Vector3.up * 3.6f * s,
                            Quaternion.Euler(0f, rot, 0f),
                            new Vector3(2.6f * s, 2.3f * s, 2.6f * s)) });
                    foliage[(shade + 1) % 5].Add(new CombineInstance { mesh = blob,
                        transform = Matrix4x4.TRS(pos + new Vector3(1.3f * s, 4.6f * s, 0.6f * s),
                            Quaternion.Euler(0f, rot + 70f, 0f),
                            new Vector3(1.8f * s, 1.6f * s, 1.8f * s)) });
                    foliage[(shade + 3) % 5].Add(new CombineInstance { mesh = blob,
                        transform = Matrix4x4.TRS(pos + new Vector3(-1.2f * s, 4.3f * s, -0.7f * s),
                            Quaternion.Euler(0f, rot + 140f, 0f),
                            new Vector3(1.6f * s, 1.5f * s, 1.6f * s)) });
                }
                else // pine: 3 tiers (taller on mountain)
                {
                    float pineH = theme == 2 ? 1.35f : 1f;
                    foliage[shade].Add(new CombineInstance { mesh = cone,
                        transform = Matrix4x4.TRS(pos + Vector3.up * 1.5f * s, Quaternion.Euler(0f, rot, 0f),
                            new Vector3(2.7f * s, 3.6f * s * pineH, 2.7f * s)) });
                    foliage[(shade + 1) % 5].Add(new CombineInstance { mesh = cone,
                        transform = Matrix4x4.TRS(pos + Vector3.up * 3.4f * s * pineH, Quaternion.Euler(0f, rot + 40f, 0f),
                            new Vector3(2.0f * s, 3.2f * s * pineH, 2.0f * s)) });
                    foliage[(shade + 2) % 5].Add(new CombineInstance { mesh = cone,
                        transform = Matrix4x4.TRS(pos + Vector3.up * 5.2f * s * pineH, Quaternion.Euler(0f, rot + 80f, 0f),
                            new Vector3(1.25f * s, 2.8f * s * pineH, 1.25f * s)) });
                }
            }
            Color[] greens = theme == 1
                ? new[] { new Color(0.10f, 0.55f, 0.20f), new Color(0.18f, 0.68f, 0.24f),
                    new Color(0.07f, 0.45f, 0.16f), new Color(0.26f, 0.72f, 0.28f),
                    new Color(0.12f, 0.60f, 0.30f) }
                : theme == 2
                ? new[] { new Color(0.06f, 0.38f, 0.20f), new Color(0.10f, 0.48f, 0.22f),
                    new Color(0.05f, 0.32f, 0.16f), new Color(0.16f, 0.55f, 0.26f),
                    new Color(0.08f, 0.42f, 0.30f) }
                : new[] { new Color(0.08f, 0.44f, 0.13f), new Color(0.14f, 0.56f, 0.16f),
                    new Color(0.06f, 0.36f, 0.10f), new Color(0.22f, 0.62f, 0.20f),
                    new Color(0.10f, 0.50f, 0.24f) }; // 5 bright greens
            // foliage speckle texture so canopies are not flat plastic
            var leafTex = Tex(128, 128, (lx, ly) =>
            {
                float lv = 0.78f + Noise(lx / 2, ly / 2) * 0.44f;
                if (Noise(lx, ly) > 0.93f) lv *= 1.3f;
                return new Color(lv, lv, lv);
            });
            for (int i = 0; i < 5; i++)
            {
                var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(foliage[i].ToArray());
                var go = new GameObject("Trees" + i); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var lm = Mat(Color.white, 0.05f, leafTex); lm.color = greens[i];
                lm.mainTextureScale = new Vector2(3f, 3f);
                go.AddComponent<MeshRenderer>().sharedMaterial = lm;
            }
            Debug.Log("[ApexLean] trees planted=" + planted + "/2100 clear-of-track");
            var tm = new Mesh(); tm.CombineMeshes(trunks.ToArray());
            var tg = new GameObject("Trunks"); tg.transform.SetParent(root, false);
            tg.AddComponent<MeshFilter>().sharedMesh = tm;
            tg.AddComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.52f, 0.38f, 0.24f), 0.05f);
        }

        static void Box(Transform root, Vector3 pos, float headingDeg, Vector3 scale, Material mat, string name)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name; b.transform.SetParent(root, false);
            b.transform.position = pos;
            b.transform.rotation = Quaternion.Euler(0f, headingDeg, 0f);
            b.transform.localScale = scale;
            Object.Destroy(b.GetComponent<Collider>());
            b.GetComponent<Renderer>().sharedMaterial = mat;
        }

        static void Buildings(Transform root, TrackCenterline t)
        {
            float x, y, z, h;
            var white = Mat(new Color(0.95f, 0.96f, 0.97f), 0.3f);
            var dark = Mat(new Color(0.15f, 0.17f, 0.21f), 0.4f);
            var red = Mat(new Color(0.88f, 0.10f, 0.12f), 0.35f);
            Color[] crowdCols = { new Color(0.90f,0.25f,0.20f), new Color(0.15f,0.35f,0.90f),
                new Color(0.98f,0.80f,0.15f), new Color(0.96f,0.96f,0.96f),
                new Color(0.15f,0.75f,0.30f), new Color(0.92f,0.45f,0.70f),
                new Color(0.55f,0.55f,0.62f), new Color(0.35f,0.28f,0.24f) };
            var crowdTex = Tex(512, 128, (px, py) =>
            {
                // individual crowd dots (heads/shirts) in seat rows
                int cx2 = px / 7, cy2 = py / 9;
                float v = Noise(cx2 * 3, cy2 * 7);
                if (py % 9 < 2) return new Color(0.30f, 0.32f, 0.38f); // seat row gap
                Color c = crowdCols[(int)(v * 8f) % 8];
                float dx = (px % 7) - 3f, dy = (py % 9) - 4f;
                if (dx * dx + dy * dy > 11f) c *= 0.55f;
                return c;
            });
            var crowd = Mat(Color.white, 0.1f, crowdTex); crowd.mainTextureScale = new Vector2(10f, 2f);
            float hd;
            // grandstands: rejection-checked, shift out if another
            // section passes behind (was unchecked = tembus risk)
            float g1 = TryBox(root, t, 30f, -44f, 4f, new Vector3(14f, 8f, 70f), crowd, "Grandstand");
            if (!float.IsNaN(g1))
            {
                PlaceBoxAt(root, t, 30f, g1, 9.2f, new Vector3(18f, 0.7f, 74f), red, "GrandstandRoof", 14.0f);
                PlaceBoxAt(root, t, 30f, g1 + 7.6f, 1.2f, new Vector3(1.2f, 2.4f, 70f), white, "GrandstandTier1", 14.0f);
                PlaceBoxAt(root, t, 30f, g1 + 7.6f, 3.4f, new Vector3(1.2f, 2.0f, 70f), red, "GrandstandTier2", 14.0f);
                for (int gi = 0; gi < 7; gi++)
                    PlaceBoxAt(root, t, -2f + gi * 10.5f, g1 + 6.5f, 4.6f,
                        new Vector3(0.35f, 9.2f, 0.35f), dark, "RoofPost", 14.0f);
            }
            float g2 = TryBox(root, t, 320f, -46f, 3.5f, new Vector3(13f, 7f, 55f), crowd, "Grandstand2");
            if (!float.IsNaN(g2)) PlaceBoxAt(root, t, 320f, g2, 8.0f, new Vector3(17f, 0.7f, 59f), dark, "Grandstand2Roof", 14.0f);
            for (int fi = 0; fi < 6; fi++)
            {
                float fl = TryBox(root, t, 6f + fi * 14f, -16.5f, 3.2f,
                    new Vector3(0.12f, 6.4f, 0.12f), dark, "FlagPole" + fi);
                if (!float.IsNaN(fl))
                    PlaceBoxAt(root, t, 6f + fi * 14f, fl, 5.9f,
                        new Vector3(0.06f, 1.0f, 1.9f), fi % 2 == 0 ? red : white, "Flag" + fi, 14.0f);
            }
            float pit = TryBox(root, t, 10f, 40f, 3.5f, new Vector3(12f, 7f, 90f), white, "PitBuilding");
            if (!float.IsNaN(pit))
            {
                PlaceBoxAt(root, t, 10f, pit, 7.4f, new Vector3(13f, 0.8f, 92f), dark, "PitRoof", 14.0f);
                PlaceBoxAt(root, t, 10f, pit, 5.6f, new Vector3(12.4f, 1.6f, 90.4f),
                    Mat(new Color(0.25f, 0.55f, 0.85f), 0.85f), "PitGlass", 14.0f);
                PlaceBoxAt(root, t, 10f, pit, 2.2f, new Vector3(12.4f, 0.9f, 90.4f), red, "PitStripe", 14.0f);
            }
            // third grandstand at a corner + marshal posts + tyre stacks
            float g3 = TryBox(root, t, 1500f, -42f, 3.2f, new Vector3(12f, 6.4f, 48f), crowd, "Grandstand3");
            if (!float.IsNaN(g3)) PlaceBoxAt(root, t, 1500f, g3, 7.2f, new Vector3(16f, 0.7f, 52f), red, "Grandstand3Roof", 14.0f);
            var orange = Mat(new Color(0.98f, 0.52f, 0.08f), 0.3f);
            var tyreM = Mat(new Color(0.10f, 0.10f, 0.12f), 0.2f);
            var tyreW = Mat(new Color(0.82f, 0.82f, 0.80f), 0.25f);
            for (float d = 150f; d < t.LapLength; d += 240f)
            {
                float ml = TryBox(root, t, d, -16.5f, 1.1f,
                    new Vector3(1.6f, 2.2f, 1.6f), orange, "MarshalPost");
                if (!float.IsNaN(ml))
                    PlaceBoxAt(root, t, d, ml, 2.45f, new Vector3(2.0f, 0.25f, 2.0f), dark, "MarshalRoof", 14.0f);
            }
            for (float d = 60f; d < t.LapLength; d += 55f)
            {
                if (Mathf.Abs(t.CurvatureAt(d)) < 0.004f) continue; // corners only
                float side = t.CurvatureAt(d) > 0f ? -15.8f : 15.8f; // outside of corner, clear of rail/fence
                float tl = TryBox(root, t, d, side, 0.28f,
                    new Vector3(1.15f, 0.5f, 1.15f), tyreM, "TyreStack");
                if (!float.IsNaN(tl))
                    for (int k = 1; k < 3; k++)
                        PlaceBoxAt(root, t, d, tl, 0.28f + k * 0.52f,
                            new Vector3(1.15f, 0.5f, 1.15f), k == 1 ? tyreW : tyreM, "TyreStack", 14.0f);
            }
            // pit building window band texture feel: repeated dark boxes
            if (!float.IsNaN(pit))
                for (int wi = 0; wi < 9; wi++)
                    PlaceBoxAt(root, t, -32f + wi * 10f, pit - 6.2f, 3.4f,
                        new Vector3(0.4f, 2.6f, 7.5f), dark, "PitWindow" + wi, 14.0f);
            // start gantry over track
            float lx, ly, lz, lh, rx, ry, rz, rh;
            t.Sample(0f, -13.4f, out lx, out ly, out lz, out lh);
            t.Sample(0f, 13.4f, out rx, out ry, out rz, out rh);
            Box(root, new Vector3(lx, ly + 3.4f, lz), lh * Mathf.Rad2Deg, new Vector3(0.5f, 6.8f, 0.5f), dark, "GantryL");
            Box(root, new Vector3(rx, ry + 3.4f, rz), rh * Mathf.Rad2Deg, new Vector3(0.5f, 6.8f, 0.5f), dark, "GantryR");
            t.Sample(0f, 0f, out x, out y, out z, out h);
            Box(root, new Vector3(x, y + 7.8f, z), h * Mathf.Rad2Deg, new Vector3(27.5f, 1.3f, 0.6f), red, "GantryBeam");
            var gantryTex = Tex(256, 32, (gx, gy) =>
            {
                if (gx < 40 || gx > 215) return ((gx / 10) + (gy / 10)) % 2 == 0 ? Color.black : Color.white;
                if (gy > 8 && gy < 24 && gx % 26 > 5 && gx % 26 < 20) return Color.white;
                return new Color(0.85f, 0.08f, 0.10f);
            }, false);
            Box(root, new Vector3(x, y + 7.8f, z), h * Mathf.Rad2Deg, new Vector3(13f, 1.05f, 0.7f),
                Mat(Color.white, 0.35f, gantryTex), "GantryPanel");
            for (int li = 0; li < 5; li++)
            {
                float gx, gy, gz, gh;
                t.Sample(0f, -3.2f + li * 1.6f, out gx, out gy, out gz, out gh);
                Box(root, new Vector3(gx, gy + 6.7f, gz), gh * Mathf.Rad2Deg,
                    new Vector3(0.55f, 0.55f, 0.3f), red, "StartLight" + li);
            }
        }

        /// Stage A density: extra grandstands/towers/light poles/
        /// braking markers/bushes, ALL rejection-checked vs every
        /// centerline section. No empty sides, no tembus.
        static void ExtraScenery(Transform root, TrackCenterline t, float minY, int theme)
        {
            Color[] cc = { new Color(0.90f,0.25f,0.20f), new Color(0.15f,0.35f,0.90f),
                new Color(0.98f,0.80f,0.15f), new Color(0.96f,0.96f,0.96f),
                new Color(0.15f,0.75f,0.30f), new Color(0.55f,0.55f,0.62f) };
            var crowdTex = Tex(512, 128, (px, py) =>
            {
                int cx2 = px / 7, cy2 = py / 9;
                if (py % 9 < 2) return new Color(0.28f, 0.30f, 0.36f);
                Color c = cc[(int)(Noise(cx2 * 5, cy2 * 11) * 6f) % 6];
                float dx = (px % 7) - 3f, dy = (py % 9) - 4f;
                if (dx * dx + dy * dy > 11f) c *= 0.55f;
                return c;
            });
            var crowdM = Mat(Color.white, 0.1f, crowdTex);
            crowdM.mainTextureScale = new Vector2(10f, 2f);
            var roofM = Mat(new Color(0.85f, 0.12f, 0.14f), 0.35f); // Stage E red roof
            var dark = Mat(new Color(0.15f, 0.17f, 0.21f), 0.4f);
            var white = Mat(new Color(0.84f, 0.85f, 0.87f), 0.3f);
            float lap = t.LapLength;
            float[] fracs = { 0.30f, 0.48f, 0.66f, 0.84f };
            for (int i = 0; i < fracs.Length; i++)
            {
                float side = i % 2 == 0 ? -46f : 46f;
                float gl = TryBox(root, t, lap * fracs[i], side, 3.4f,
                    new Vector3(13f, 6.8f, 52f), crowdM, "GrandstandX" + i);
                if (!float.IsNaN(gl))
                    PlaceBoxAt(root, t, lap * fracs[i], gl, 7.6f,
                        new Vector3(17f, 0.7f, 56f), roofM, "GrandstandXRoof" + i, 14.0f);
            }
            Color[] towerCols = { new Color(0.88f,0.18f,0.18f), new Color(0.12f,0.38f,0.85f),
                new Color(0.95f,0.72f,0.15f), new Color(0.12f,0.68f,0.38f) };
            for (int i = 0; i < 8; i++)
            {
                float side = i % 2 == 0 ? 30f : -30f;
                TryBox(root, t, lap * (0.08f + i * 0.115f), side, 6f,
                    new Vector3(3.2f, 12f, 3.2f),
                    Mat(towerCols[i % 4], 0.35f), "Tower" + i);
            }
            // light poles both sides, checked
            for (float d = 60f; d < lap; d += 130f)
                for (int s = -1; s <= 1; s += 2)
                {
                    float pl = TryBox(root, t, d + (s > 0 ? 65f : 0f), s * 16.8f, 4.5f,
                        new Vector3(0.22f, 9f, 0.22f), dark, "LightPole");
                    if (!float.IsNaN(pl))
                    {
                        if (LightHeadMats[theme] == null)
                            LightHeadMats[theme] = Mat(new Color(0.92f, 0.93f, 0.95f), 0.3f);
                        PlaceBoxAt(root, t, d + (s > 0 ? 65f : 0f), pl - s * 0.8f, 9.0f,
                            new Vector3(1.8f, 0.25f, 0.5f), LightHeadMats[theme], "LightHead", 14.0f);
                    }
                }
            // braking marker boards outside corners
            for (float d = 80f; d < lap; d += 55f)
            {
                if (Mathf.Abs(t.CurvatureAt(d + 60f)) < 0.006f) continue;
                float side = t.CurvatureAt(d + 60f) > 0f ? -15.9f : 15.9f;
                TryBox(root, t, d, side, 0.9f, new Vector3(0.18f, 1.1f, 1.4f),
                    white, "BrakeMarker");
            }
            // bushes merged, rejection-checked like trees
            var cone = BlobMesh(7, 4);
            var bushes = new List<CombineInstance>();
            var rng = new System.Random(777);
            int planted = 0;
            for (int i = 0; i < 1300; i++)
            {
                float x = 0, y = 0, z = 0, h = 0, sc = 1f; bool ok = false;
                for (int a = 0; a < 10 && !ok; a++)
                {
                    float d = (float)rng.NextDouble() * lap;
                    float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                    float lat = side * (18f + (float)rng.NextDouble() * 28f);
                    t.Sample(d, lat, out x, out y, out z, out h);
                    sc = 0.7f + (float)rng.NextDouble() * 1.1f;
                    ok = ClearOfTrack(t, x, z, 14.5f + 1.8f * sc);
                }
                if (!ok) continue;
                planted++;
                float baseY = GroundYAt(t, x, z, minY - 0.35f) - 0.15f;
                bushes.Add(new CombineInstance { mesh = cone,
                    transform = Matrix4x4.TRS(new Vector3(x, baseY + 0.8f * sc, z),
                        Quaternion.Euler(0f, sc * 137f, 0f),
                        new Vector3(1.7f * sc, 1.05f * sc, 1.7f * sc)) });
                bushes.Add(new CombineInstance { mesh = cone,
                    transform = Matrix4x4.TRS(new Vector3(x + 0.9f * sc, baseY + 0.55f * sc, z + 0.4f * sc),
                        Quaternion.Euler(0f, sc * 251f, 0f),
                        new Vector3(1.1f * sc, 0.75f * sc, 1.1f * sc)) });
            }
            var bm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            bm.CombineMeshes(bushes.ToArray());
            var bg = new GameObject("Bushes"); bg.transform.SetParent(root, false);
            bg.AddComponent<MeshFilter>().sharedMesh = bm;
            bg.AddComponent<MeshRenderer>().sharedMaterial =
                Mat(theme == 2 ? new Color(0.06f, 0.38f, 0.18f)
                               : new Color(0.08f, 0.48f, 0.12f), 0.05f);
            Debug.Log("[ApexLean] bushes planted=" + planted + "/1300 clear-of-track");
        }

        /// Soft blob shadow quad that follows a bike (cheap, WebGL-safe).
        public static Transform BlobShadow(Transform parent)
        {
            var tex = Tex(128, 128, (x, y) =>
            {
                float dx = (x - 63.5f) / 63.5f, dy = (y - 63.5f) / 63.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - r); a *= a;
                return new Color(0f, 0f, 0f, a * 0.58f); // Stage E soft contact
            }, false);
            var m = new Material(Shader.Find("Sprites/Default"));
            m.mainTexture = tex; m.color = Color.white; m.renderQueue = 3000;
            var group = new GameObject("BlobShadow").transform;
            group.SetParent(parent, false);
            // wide soft penumbra + tight dark contact core under tyres
            foreach (var spec in new[] { new Vector3(0.20f, 0f, 0.32f),
                                         new Vector3(0.085f, 0.012f, 0.19f) })
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Plane);
                quad.name = "BlobQuad"; quad.transform.SetParent(group, false);
                quad.transform.localPosition = new Vector3(0f, spec.y, 0f);
                quad.transform.localScale = new Vector3(spec.x, 1f, spec.z);
                Object.Destroy(quad.GetComponent<Collider>());
                var r = quad.GetComponent<Renderer>();
                r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return group;
        }
    }
}
