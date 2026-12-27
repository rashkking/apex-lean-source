using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
namespace ApexLean.Editor
{
    /// Headless builds: Unity -batchmode -quit -executeMethod
    /// ApexLean.Editor.BuildScript.BuildWebGL / BuildIOS
    /// iOS output is an Xcode project; signing/IPA needs macOS + the
    /// user's Apple account (documented in README, never faked here).
    public static class BuildScript
    {
        static readonly string[] Scenes = { "Assets/Scenes/Main.unity" };

        public static void BuildWebGL()
        {
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;
            PlayerSettings.companyName = "King Yarrr";
            PlayerSettings.productName = "Apex Lean";
            // GitHub Pages cannot set Content-Encoding headers, so gzip
            // plus Unity's JS decompression fallback is the compatible
            // choice for Safari iOS (visual quality untouched).
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.template = "PROJECT:ApexLean";
            // Stage E size audit: high managed stripping (engine code
            // already stripped). Verified by headless capture run.
            PlayerSettings.SetManagedStrippingLevel(
                UnityEditor.Build.NamedBuildTarget.WebGL,
                ManagedStrippingLevel.High);
            EnsureAlwaysIncluded("Standard"); // runtime procedural materials + glTF rebind
            EnsureAlwaysIncluded("Sprites/Default");
            Build(BuildTarget.WebGL, "Builds/WebGL");
        }
        public static void BuildIOS()
        {
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            Build(BuildTarget.iOS, "Builds/iOS");
        }
        static void EnsureAlwaysIncluded(string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) { Debug.LogError("[ApexLean] shader not found: " + shaderName); return; }
            var gs = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.GraphicsSettings>(
                "ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs);
            var arr = so.FindProperty("m_AlwaysIncludedShaders");
            for (int i = 0; i < arr.arraySize; i++)
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == shader) return;
            arr.InsertArrayElementAtIndex(arr.arraySize);
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = shader;
            so.ApplyModifiedProperties();
            Debug.Log("[ApexLean] always-included shader added: " + shaderName);
        }
        static void Build(BuildTarget target, string path)
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = Scenes, locationPathName = path, target = target,
                options = BuildOptions.None
            });
            Debug.Log("[ApexLean] build " + target + " result=" + report.summary.result
                + " size=" + report.summary.totalSize + " errors=" + report.summary.totalErrors);
            if (report.summary.result != BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }

        public static void LeanTest()
        {
            var sb = new System.Text.StringBuilder();
            float dt = 1f / 120f;
            foreach (float kmh in new[] { 60f, 85f, 110f, 150f, 200f })
            foreach (float steer in new[] { -1f, 1f, 0.5f })
            {
                var p = new Core.MotorcyclePhysics();
                p.SpeedKmh = kmh; p.Gear = kmh < 90 ? 2 : kmh < 140 ? 3 : kmh < 200 ? 4 : 5;
                p.Steer = steer;
                float t50 = -1f, maxLean = 0f;
                for (int i = 0; i < 240; i++) // 2 s full steer, throttle held
                {
                    p.Step(dt, true, false);
                    maxLean = Mathf.Max(maxLean, Mathf.Abs(p.Lean));
                    if (t50 < 0f && Mathf.Abs(p.Lean) * Mathf.Rad2Deg >= 50f) t50 = i * dt;
                }
                float leanDeg = p.Lean * Mathf.Rad2Deg;
                float headingDeg = p.Heading * Mathf.Rad2Deg;
                // exit: release steer, time back under 5 deg
                p.Steer = 0f; float tUp = -1f;
                for (int i = 0; i < 240; i++)
                {
                    p.Step(dt, true, false);
                    if (tUp < 0f && Mathf.Abs(p.Lean) * Mathf.Rad2Deg < 5f) { tUp = i * dt; break; }
                }
                sb.AppendLine("kmh=" + kmh + " steer=" + steer
                    + " leanDeg=" + leanDeg.ToString("0.0")
                    + " maxLeanDeg=" + (maxLean * Mathf.Rad2Deg).ToString("0.0")
                    + " headingDeg2s=" + headingDeg.ToString("0.0")
                    + " t50=" + (t50 < 0 ? "never" : t50.ToString("0.00") + "s")
                    + " tUpright=" + (tUp < 0 ? ">2s" : tUp.ToString("0.00") + "s")
                    + " slide=" + p.Slide.ToString("0.00")
                    + " crashed=" + p.Crashed + " speedEnd=" + p.SpeedKmh.ToString("0"));
            }
            string result = sb.ToString();
            Debug.Log("[ApexLean] LEAN SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/lean-selftest.txt", result);
        }

        public static void CollisionTest()
        {
            var go = new GameObject("CollisionTest");
            var rm = go.AddComponent<Gameplay.RaceManager>();
            string result = rm.CollisionSelfTest();
            Debug.Log("[ApexLean] COLLISION SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/collision-selftest.txt", result);
        }

        public static void BrakeTest()
        {
            var sb = new System.Text.StringBuilder();
            float dt = 1f / 120f;
            foreach (float start in new[] { 120f, 200f, 260f })
            {
                var p = new Core.MotorcyclePhysics();
                p.SpeedKmh = start; p.Gear = start < 140 ? 3 : start < 220 ? 5 : 6;
                float dist = 0f, t = 0f, maxLoad = 0f, maxPitch = 0f, maxStop = 0f;
                while (p.SpeedKmh > 50f && t < 12f)
                {
                    p.Step(dt, false, true);
                    dist += p.SpeedKmh / 3.6f * dt; t += dt;
                    maxLoad = Mathf.Max(maxLoad, p.LoadF);
                    maxPitch = Mathf.Max(maxPitch, p.Pitch);
                    maxStop = Mathf.Max(maxStop, p.Stoppie);
                }
                sb.AppendLine("brake " + start + "->50kmh dist=" + dist.ToString("0.0")
                    + "m time=" + t.ToString("0.00") + "s maxLoadF=" + maxLoad.ToString("0.00")
                    + " maxPitchDeg=" + (maxPitch * Mathf.Rad2Deg).ToString("0.0")
                    + " maxStoppie=" + maxStop.ToString("0.00")
                    + " gripUseF=" + p.GripUseF.ToString("0.00") + " crashed=" + p.Crashed);
            }
            // wheel spin math: omega = v/r, revs per second
            foreach (float kmh in new[] { 60f, 120f, 200f })
            {
                float omega = kmh / 3.6f / 0.30f;
                sb.AppendLine("wheel " + kmh + "kmh omega=" + omega.ToString("0.0")
                    + "rad/s revs=" + (omega / (2f * Mathf.PI)).ToString("0.0") + "/s");
            }
            string result = sb.ToString();
            Debug.Log("[ApexLean] BRAKE SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/brake-selftest.txt", result);
        }


        public static void PhysTest()
        {
            var sb = new System.Text.StringBuilder();
            float dt = 1f / 120f;
            System.Func<Core.MotorcyclePhysics> mk = () => new Core.MotorcyclePhysics();
            // PWR 0 vs 3: 0-100 km/h
            foreach (int pwr in new[] { 0, 3 })
            {
                var p = mk(); p.Setup.Pwr = pwr; float t = 0f;
                while (p.SpeedKmh < 100f && t < 15f) { p.Step(dt, true, false); t += dt; }
                sb.AppendLine("PWR" + pwr + " 0-100kmh t=" + t.ToString("0.00") + "s gear=" + p.Gear);
            }
            // AW 0 vs 3: full gas gear1 from 30, peak wheelie + speed after 2s
            foreach (int aw in new[] { 0, 3 })
            {
                var p = mk(); p.Setup.Aw = aw; p.SpeedKmh = 30f; float peak = 0f;
                for (int i = 0; i < 240; i++) { p.Step(dt, true, false); peak = Mathf.Max(peak, p.Wheelie); }
                sb.AppendLine("AW" + aw + " wheeliePeak=" + peak.ToString("0.00")
                    + " pitchDeg=" + (p.Pitch * Mathf.Rad2Deg).ToString("0.0") + " speed2s=" + p.SpeedKmh.ToString("0"));
            }
            // TCS 0 vs 3: leaned 55deg, 110kmh, full gas 1.5s -> slide
            foreach (int tcs in new[] { 0, 3 })
            {
                var p = mk(); p.Setup.Tcs = tcs; p.SpeedKmh = 110f; p.Gear = 3;
                p.Lean = 0.96f; p.Steer = 0.85f; float peakSlide = 0f; float tcsCut = 0f;
                for (int i = 0; i < 180; i++) { p.Lean = 0.96f; p.Step(dt, true, false); peakSlide = Mathf.Max(peakSlide, p.Slide); tcsCut = Mathf.Max(tcsCut, p.TcsCut); }
                sb.AppendLine("TCS" + tcs + " lean55 gas slidePeak=" + peakSlide.ToString("0.00")
                    + " tcsCut=" + tcsCut.ToString("0.00") + " crashed=" + p.Crashed + " tempR=" + p.TireTempR.ToString("0"));
            }
            // EBS 0 vs 3: coast-down engine braking 180 gear4, 2s no throttle
            foreach (int ebs in new[] { 0, 3 })
            {
                var p = mk(); p.Setup.Ebs = ebs; p.SpeedKmh = 180f; p.Gear = 4; p.Setup.AutoGear = false;
                float eb = 0f;
                for (int i = 0; i < 240; i++) { p.Step(dt, false, false); eb = p.EngineBrake; }
                sb.AppendLine("EBS" + ebs + " coast180 2s speed=" + p.SpeedKmh.ToString("0")
                    + " engineBrake=" + eb.ToString("0.0") + " drag=" + p.DragDecel.ToString("0.0"));
            }
            // Drag only feel: 260 coast gear6 EBS3
            {
                var p = mk(); p.Setup.Ebs = 3; p.SpeedKmh = 260f; p.Gear = 6; p.Setup.AutoGear = false;
                float drag0 = 0f;
                for (int i = 0; i < 120; i++) { p.Step(dt, false, false); if (i == 0) drag0 = p.DragDecel; }
                sb.AppendLine("DRAG coast260 1s speed=" + p.SpeedKmh.ToString("0") + " dragDecel0=" + drag0.ToString("0.0"));
            }
            // Tire temp/wear grip: cold vs optimal vs hot vs worn (brake gripUse at same demand)
            foreach (var tc in new[] { new[]{45f,0f}, new[]{95f,0f}, new[]{135f,0f}, new[]{95f,0.8f} })
            {
                var p = mk(); p.SpeedKmh = 160f; p.Gear = 4; p.TireTempF = tc[0]; p.TireWearF = tc[1];
                p.TireTempR = tc[0]; p.TireWearR = tc[1];
                for (int i = 0; i < 60; i++) { p.TireTempF = tc[0]; p.TireTempR = tc[0]; p.Step(dt, false, true); }
                sb.AppendLine("TIRE temp=" + tc[0] + " wear=" + tc[1] + " gripF=" + p.GripF.ToString("0.00")
                    + " gripUseF=" + p.GripUseF.ToString("0.00") + " speedAfterBrake0.5s=" + p.SpeedKmh.ToString("0"));
            }
            // Front tuck warning: trail brake leaned
            {
                var p = mk(); p.SpeedKmh = 120f; p.Gear = 3; bool warn = false; float push = 0f, gu = 0f;
                for (int i = 0; i < 180; i++) { p.Lean = 0.9f; p.Steer = 0.8f; p.Step(dt, false, true); warn |= p.TuckWarn; push = Mathf.Max(push, p.FrontPush); gu = Mathf.Max(gu, p.GripUseF); }
                sb.AppendLine("FRONT trailbrake lean52 warn=" + warn + " frontPushPeak=" + push.ToString("0.00")
                    + " gripUseFpeak=" + gu.ToString("0.00") + " crashed=" + p.Crashed + " speed=" + p.SpeedKmh.ToString("0"));
            }
            // Off-track gravel vs asphalt coast+gas
            foreach (bool off in new[] { false, true })
            {
                var p = mk(); p.SpeedKmh = 150f; p.Gear = 4; p.OffTrack = off; p.Lat = off ? 9f : 0f;
                float shake = 0f;
                for (int i = 0; i < 240; i++) { p.OffTrack = off; p.Step(dt, true, false); shake = Mathf.Max(shake, p.Shake); }
                sb.AppendLine((off ? "GRAVEL" : "ASPHALT") + " gas150 2s speed=" + p.SpeedKmh.ToString("0")
                    + " shake=" + shake.ToString("0.00") + " gripR=" + p.GripR.ToString("0.00"));
            }
            // Kerb rumble
            {
                var p = mk(); p.SpeedKmh = 140f; p.Gear = 4; p.Lat = 5.6f; float bump = 0f, shake = 0f;
                for (int i = 0; i < 240; i++) { p.Lat = 5.6f; p.Step(dt, true, false); bump = Mathf.Max(bump, Mathf.Abs(p.KerbBump)); shake = Mathf.Max(shake, p.Shake); }
                sb.AppendLine("KERB 140 bumpPeak=" + bump.ToString("0.00") + " shake=" + shake.ToString("0.00") + " kerb=" + p.Kerb);
            }

            // ---- Playtest-like (2026-12-26 iPhone video fixes) ----
            // 1) Digital pad steer: centre-pad touch = 0.78, tapped 0.7s
            //    on / 0.3s off like a human thumb, at corner speeds.
            foreach (float kmh in new[] { 85f, 110f, 140f })
            {
                var p = mk(); p.SpeedKmh = kmh; p.Gear = kmh < 100 ? 3 : 4;
                float peak = 0f, t45 = -1f;
                for (int i = 0; i < 360; i++)
                {
                    float phase = (i * dt) % 1.0f;
                    p.Steer = phase < 0.7f ? 0.78f : 0f;
                    p.Step(dt, true, false);
                    peak = Mathf.Max(peak, Mathf.Abs(p.Lean));
                    if (t45 < 0f && Mathf.Abs(p.Lean) * Mathf.Rad2Deg >= 45f) t45 = i * dt;
                }
                sb.AppendLine("PLAYTEST lean pad0.78 kmh=" + kmh + " peakDeg=" + (peak * Mathf.Rad2Deg).ToString("0")
                    + " t45=" + (t45 < 0 ? "never" : t45.ToString("0.00") + "s") + " crashed=" + p.Crashed);
            }
            // 2) Tyre temp over 30 s hard riding (lean+gas+brake cycles)
            {
                var p = mk(); p.SpeedKmh = 130f; p.Gear = 4; float maxF = 0f, maxR = 0f;
                for (int i = 0; i < 3600; i++)
                {
                    float ph = (i * dt) % 4f;
                    p.Steer = ph < 2f ? 0.8f : 0f; p.Lean = ph < 2f ? 0.9f : p.Lean;
                    p.Step(dt, ph >= 1f && ph < 3f, ph >= 3f);
                    if (p.SpeedKmh < 90f) p.SpeedKmh = 130f;
                    maxF = Mathf.Max(maxF, p.TireTempF); maxR = Mathf.Max(maxR, p.TireTempR);
                }
                sb.AppendLine("PLAYTEST temp30s maxF=" + maxF.ToString("0") + "C maxR=" + maxR.ToString("0")
                    + "C endF=" + p.TireTempF.ToString("0") + " endR=" + p.TireTempR.ToString("0"));
            }
            // 3) Gear sweep: full gas 60->200, record gear at speeds
            {
                var p = mk(); p.SpeedKmh = 60f; p.Gear = 2; var marks = new System.Collections.Generic.List<string>();
                float[] want = { 80f, 100f, 120f, 140f, 160f, 180f, 200f }; int wi = 0; float t = 0f;
                while (wi < want.Length && t < 30f)
                {
                    p.Step(dt, true, false); t += dt;
                    if (p.SpeedKmh >= want[wi]) { marks.Add(want[wi].ToString("0") + "kmh=G" + p.Gear + "/rpm" + p.Rpm.ToString("0.00")); wi++; }
                }
                sb.AppendLine("PLAYTEST gears " + string.Join(" ", marks.ToArray()));
            }
            // 4) Start balance: player vs fastest rival, straight, 8 s.
            //    Rival starts 50 m ahead (grid), both full gas from 0.
            {
                var track = new Core.TrackCenterline { Step = 8f };
                for (int i = 0; i < 400; i++) track.Points.Add(new[] { 0f, 0f, i * 8f });
                var rivals = Core.RivalAI.CreateGrid();
                var traffic = new System.Collections.Generic.List<Core.RivalAI.Traffic>();
                var p = mk(); float pDist = 0f;
                for (int i = 0; i < 960; i++)
                {
                    p.Step(dt, true, false); pDist += p.SpeedKmh / 3.6f * dt;
                    traffic.Clear();
                    foreach (var r in rivals) traffic.Add(new Core.RivalAI.Traffic { Dist = r.Dist, Lat = r.Lat, SpeedKmh = r.SpeedKmh });
                    traffic.Add(new Core.RivalAI.Traffic { Dist = pDist, Lat = 0f, SpeedKmh = p.SpeedKmh });
                    foreach (var r in rivals) r.Step(dt, track, traffic);
                }
                float best = 0f; foreach (var r in rivals) best = Mathf.Max(best, r.Dist);
                sb.AppendLine("PLAYTEST start8s playerDist=" + pDist.ToString("0") + "m playerKmh=" + p.SpeedKmh.ToString("0")
                    + " leaderDist=" + best.ToString("0") + "m gap=" + (pDist - best).ToString("0") + "m");
            }
            // 5) Vertical bounce amplitude: rotating squash removed.
            sb.AppendLine("PLAYTEST bounce frontTyreDia=0.575m squashOld=0.955 ampOldPP="
                + (0.575f * 0.045f * 1000f).ToString("0") + "mm ampNewPP=~1.4mm(engine vib only)");
            string result = sb.ToString();
            Debug.Log("[ApexLean] PHYS SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/phys-selftest.txt", result);
        }

        /// PhysVis2: AI behaviour on the real Jerez centerline, 120 s
        /// race sim with a dummy player mid-pack. Counts overtake /
        /// defend / avoid / mistake events, pace, off-track time.
        public static void AiTest()
        {
            var sb = new System.Text.StringBuilder();
            float dt = 1f / 120f;
            var track = new Core.TrackCenterline();
            string json = System.IO.File.ReadAllText(
                "Assets/StreamingAssets/centerline.json");
            var nums = System.Text.RegularExpressions.Regex.Matches(json, @"-?\d+\.\d+|-?\d+");
            track.Step = float.Parse(nums[0].Value, System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 1; i + 2 < nums.Count; i += 3)
                track.Points.Add(new[] {
                    float.Parse(nums[i].Value, System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(nums[i + 1].Value, System.Globalization.CultureInfo.InvariantCulture),
                    -float.Parse(nums[i + 2].Value, System.Globalization.CultureInfo.InvariantCulture) });
            var rivals = Core.RivalAI.CreateGrid();
            var traffic = new System.Collections.Generic.List<Core.RivalAI.Traffic>();
            float playerDist = 0f, playerKmh = 0f;
            int slipTicks = 0, brakeTicks = 0;
            var modeTicks = new System.Collections.Generic.Dictionary<string, int>();
            for (int i = 0; i < 120 * 120; i++)
            {
                // dummy player: pace ~ rival mid, slight sine lat
                playerKmh += Mathf.Clamp(185f - playerKmh, -40f * dt, 12f * dt);
                playerDist += playerKmh / 3.6f * dt;
                traffic.Clear();
                foreach (var r in rivals) traffic.Add(new Core.RivalAI.Traffic { Dist = r.Dist, Lat = r.Lat, SpeedKmh = r.SpeedKmh });
                traffic.Add(new Core.RivalAI.Traffic { Dist = playerDist, Lat = Mathf.Sin(i * dt * 0.25f) * 2f, SpeedKmh = playerKmh });
                foreach (var r in rivals)
                {
                    r.Step(dt, track, traffic);
                    if (r.Slipstream) slipTicks++;
                    if (r.Braking) brakeTicks++;
                    int c; modeTicks.TryGetValue(r.Mode, out c); modeTicks[r.Mode] = c + 1;
                }
            }
            sb.AppendLine("AI lap=" + track.LapLength.ToString("0") + "m sim=120s playerDist=" + playerDist.ToString("0") + "m");
            foreach (var r in rivals)
                sb.AppendLine("AI " + r.Code + " " + r.Name + " dist=" + r.Dist.ToString("0")
                    + "m kmh=" + r.SpeedKmh.ToString("0") + " lat=" + r.Lat.ToString("0.0")
                    + " overtakes=" + r.Overtakes + " defends=" + r.Defends
                    + " avoids=" + r.Avoids + " mistakes=" + r.Mistakes
                    + " offTrack=" + r.OffTrackTime.ToString("0.0") + "s mode=" + r.Mode);
            foreach (var kv in modeTicks)
                sb.AppendLine("AI modeTicks " + kv.Key + "=" + kv.Value);
            sb.AppendLine("AI slipstreamTicks=" + slipTicks + " brakingTicks=" + brakeTicks);
            string result = sb.ToString();
            Debug.Log("[ApexLean] AI SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/ai-selftest.txt", result);
        }


        static Core.TrackCenterline LoadTrack()
        {
            var track = new Core.TrackCenterline();
            string json = System.IO.File.ReadAllText(
                "Assets/StreamingAssets/centerline.json");
            var nums = System.Text.RegularExpressions.Regex.Matches(json, @"-?\d+\.\d+|-?\d+");
            track.Step = float.Parse(nums[0].Value, System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 1; i + 2 < nums.Count; i += 3)
                track.Points.Add(new[] {
                    float.Parse(nums[i].Value, System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(nums[i + 1].Value, System.Globalization.CultureInfo.InvariantCulture),
                    -float.Parse(nums[i + 2].Value, System.Globalization.CultureInfo.InvariantCulture) });
            return track;
        }

        /// Stage B logic proof: modes, countdown lights, pause freeze,
        /// crash->respawn penalty, wrong-way, results ordering.

        public static void Lanjut2Test()
        {
            var sb = new System.Text.StringBuilder();
            float dt = 1f / 120f;
            // Player corner sequence: 110 km/h, steer in 1.2 s, hold, exit gas
            var p = new Core.MotorcyclePhysics();
            p.SpeedKmh = 110f; p.Gear = 3;
            float maxLean = 0f, maxYaw = 0f, maxSlip = 0f, minLoad = 1f, maxLoad = 0f;
            for (int i = 0; i < 600; i++)
            {
                float t = i * dt;
                p.Steer = t < 0.4f ? t / 0.4f : t < 3f ? 1f : Mathf.Max(0f, 1f - (t - 3f) / 0.6f);
                p.Step(dt, t > 2.6f, t < 0.5f);
                maxLean = Mathf.Max(maxLean, Mathf.Abs(p.Lean));
                maxYaw = Mathf.Max(maxYaw, Mathf.Abs(p.YawRate));
                maxSlip = Mathf.Max(maxSlip, Mathf.Abs(p.SlipAngle));
                minLoad = Mathf.Min(minLoad, p.LoadF); maxLoad = Mathf.Max(maxLoad, p.LoadF);
                if (i % 60 == 0)
                    sb.AppendLine("seq t=" + t.ToString("0.0") + " kmh=" + p.SpeedKmh.ToString("0")
                        + " lean=" + (p.Lean * Mathf.Rad2Deg).ToString("0")
                        + " yaw=" + p.YawRate.ToString("0.00")
                        + " loadF=" + p.LoadF.ToString("0.00")
                        + " pitch=" + (p.Pitch * Mathf.Rad2Deg).ToString("0.0")
                        + " slip=" + (p.SlipAngle * Mathf.Rad2Deg).ToString("0.0"));
            }
            sb.AppendLine("player maxLean=" + (maxLean * Mathf.Rad2Deg).ToString("0.0")
                + " maxYaw=" + maxYaw.ToString("0.00") + " maxSlipDeg=" + (maxSlip * Mathf.Rad2Deg).ToString("0.0")
                + " loadF=" + minLoad.ToString("0.00") + ".." + maxLoad.ToString("0.00")
                + " crashed=" + p.Crashed);
            // AI full lap Jerez: lean cap, lean rate, pedal smoothness
            var track = LoadTrack();
            var rivals = Core.RivalAI.CreateGrid();
            var traffic = new System.Collections.Generic.List<Core.RivalAI.Traffic>();
            float aiMaxLean = 0f, aiMaxLeanRate = 0f, aiMaxJerk = 0f;
            var prevLean = new float[10]; var prevAccel = new float[10];
            for (int i = 0; i < 120 * 150; i++)
            {
                traffic.Clear();
                foreach (var r in rivals)
                    traffic.Add(new Core.RivalAI.Traffic { Dist = r.Dist, Lat = r.Lat, SpeedKmh = r.SpeedKmh });
                for (int k = 0; k < rivals.Length; k++)
                {
                    rivals[k].Step(dt, track, traffic);
                    aiMaxLean = Mathf.Max(aiMaxLean, Mathf.Abs(rivals[k].Lean));
                    aiMaxLeanRate = Mathf.Max(aiMaxLeanRate,
                        Mathf.Abs(rivals[k].Lean - prevLean[k]) / dt);
                    aiMaxJerk = Mathf.Max(aiMaxJerk,
                        Mathf.Abs(rivals[k].AccelKmh - prevAccel[k]) / dt);
                    prevLean[k] = rivals[k].Lean; prevAccel[k] = rivals[k].AccelKmh;
                }
            }
            foreach (var r in rivals)
                sb.AppendLine("ai " + r.Code + " dist=" + r.Dist.ToString("0")
                    + " kmh=" + r.SpeedKmh.ToString("0") + " offT=" + r.OffTrackTime.ToString("0.0")
                    + " overtakes=" + r.Overtakes + " mode=" + r.Mode);
            sb.AppendLine("ai maxLeanDeg=" + (aiMaxLean * Mathf.Rad2Deg).ToString("0.0")
                + " maxLeanRateDegS=" + (aiMaxLeanRate * Mathf.Rad2Deg).ToString("0")
                + " maxJerkKmhS2=" + aiMaxJerk.ToString("0"));
            string result = sb.ToString();
            Debug.Log("[ApexLean] LANJUT2 SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/lanjut2-selftest.txt", result);
        }
        public static void StageBTest()
        {
            var sb = new System.Text.StringBuilder();
            var go = new GameObject("StageBTest");
            var rm = go.AddComponent<Gameplay.RaceManager>();
            rm.Track = LoadTrack();
            foreach (var mode in new[] { Gameplay.RaceManager.Mode.Quick,
                    Gameplay.RaceManager.Mode.Race, Gameplay.RaceManager.Mode.TimeTrial,
                    Gameplay.RaceManager.Mode.Practice })
            {
                rm.StartRace(mode);
                sb.AppendLine("MODE " + mode + " laps=" + rm.TotalLaps
                    + " rivals=" + rm.ActiveRivals + " grid=" + rm.GridSize
                    + " state=" + rm.RaceState + " pos=P" + rm.PlayerPosition());
            }
            // countdown lights sequence
            rm.StartRace(Gameplay.RaceManager.Mode.Quick);
            var lights = new System.Collections.Generic.List<string>();
            for (int i = 0; i < 200 && rm.RaceState == Gameplay.RaceManager.State.Countdown; i++)
            { rm.Tick(1f / 60f, true, false, 0f); lights.Add(rm.LightsLit.ToString()); }
            sb.AppendLine("COUNTDOWN lightsSeq=" + string.Join(",", lights.ToArray())
                + " state=" + rm.RaceState + " playerKmh=" + rm.Player.SpeedKmh.ToString("0"));
            // pause freeze
            for (int i = 0; i < 300; i++) rm.Tick(1f / 60f, true, false, 0f);
            float d0 = rm.PlayerDist, t0 = rm.RaceTime;
            rm.SetPaused(true);
            for (int i = 0; i < 300; i++) rm.Tick(1f / 60f, true, false, 0f);
            sb.AppendLine("PAUSE distFrozen=" + (rm.PlayerDist == d0)
                + " timeFrozen=" + (rm.RaceTime == t0) + " state=" + rm.RaceState);
            rm.SetPaused(false);
            // crash -> slide -> respawn + penalty
            rm.PlacePlayerAtDist(900f, 0f); rm.PlayerDist = 900f;
            rm.Player.SpeedKmh = 140f; rm.Player.Lean = 0.9f; rm.Player.Crashed = true;
            float pen0 = rm.PenaltyTotal; rm.BeginCrash();
            float maxCrashLean = 0f;
            for (int i = 0; i < 60 * 6 && rm.Player.Crashed; i++)
            { rm.Tick(1f / 60f, false, false, 0f);
              maxCrashLean = Mathf.Max(maxCrashLean, Mathf.Abs(rm.CrashLean)); }
            sb.AppendLine("CRASH maxLeanDeg=" + (maxCrashLean * Mathf.Rad2Deg).ToString("0")
                + " respawned=" + !rm.Player.Crashed
                + " penaltyAdded=" + (rm.PenaltyTotal - pen0).ToString("0")
                + " speedAfter=" + rm.Player.SpeedKmh.ToString("0")
                + " crashes=" + rm.CrashCount + " respawns=" + rm.RespawnCount);
            // wrong way
            rm.PlacePlayerAtDist(1200f, 0f); rm.PlayerDist = 1200f;
            rm.Player.Heading += Mathf.PI; rm.Player.SpeedKmh = 80f; rm.Player.Gear = 2;
            for (int i = 0; i < 30; i++) rm.Tick(1f / 60f, true, false, 0f);
            sb.AppendLine("WRONGWAY detected=" + rm.WrongWay);
            rm.Respawn(true);
            sb.AppendLine("RESET wrongWayCleared=" + !rm.WrongWay
                + " penaltyTotal=" + rm.PenaltyTotal.ToString("0"));
            // off-track slowdown vs on-track (same input 3 s from 150)
            foreach (bool off in new[] { false, true })
            {
                rm.PlacePlayerAtDist(150f, off ? 10f : 0f); rm.PlayerDist = 150f;
                rm.Player.SpeedKmh = 150f; rm.Player.Gear = 4; rm.Player.Lean = 0f;
                rm.Player.Crashed = false;
                for (int i = 0; i < 90; i++) rm.Tick(1f / 60f, true, false, 0f);
                sb.AppendLine("OFFTRACK off=" + off + " speed1.5s=" + rm.Player.SpeedKmh.ToString("0")
                    + " lat=" + rm.Player.Lat.ToString("0.0") + " offTimer=" + rm.OffTrackTimer.ToString("0.0"));
            }
            // results ordering
            rm.QaForceResults();
            var rows = rm.BuildResults();
            var order = new System.Collections.Generic.List<string>();
            foreach (var r in rows) order.Add(r.Code + (r.Finished ? "(" + r.FinishTime.ToString("0") + ")" : ""));
            sb.AppendLine("RESULTS order=" + string.Join(" ", order.ToArray())
                + " playerPos=P" + rm.PlayerPosition());
            string result = sb.ToString();
            Debug.Log("[ApexLean] STAGEB SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/stageb-selftest.txt", result);
        }

        /// Full Quick Race (3 laps) sim: autopilot player (curvature
        /// target speed + heading/lat steering) vs 10 AI. Proves race
        /// completes, positions/gaps sane, AI off-track ~0.
        public static void RaceSimTest() { RaceSim(LoadTrack(), 0, "/tmp/racesim-selftest.txt"); }
        public static void Track2RaceSimTest()
        { RaceSim(Gameplay.CoastalTrack.Build(), 1, "/tmp/racesim2-selftest.txt"); }
        public static void Track3RaceSimTest()
        { RaceSim(Gameplay.MountainTrack.Build(), 2, "/tmp/racesim3-selftest.txt"); }
        static void RaceSim(Core.TrackCenterline track, int trackId, string outFile)
        {
            var sb = new System.Text.StringBuilder();
            var go = new GameObject("RaceSimTest");
            var rm = go.AddComponent<Gameplay.RaceManager>();
            rm.Track = track; rm.TrackId = trackId; rm.RecordProgress = false;
            rm.StartRace(Gameplay.RaceManager.Mode.Quick);
            rm.Countdown = 0f; rm.RaceState = Gameplay.RaceManager.State.Racing;
            float dt = 1f / 60f, simT = 0f, playerOff = 0f;
            int posMin = 99, posMax = 0;
            while (rm.RaceState == Gameplay.RaceManager.State.Racing && simT < 900f)
            {
                // autopilot: AI-style target speed, steer to racing line
                float target = 272f;
                for (float look = 20f; look <= 230f; look += 15f)
                {
                    float curv = Mathf.Abs(rm.Track.CurvatureAt(rm.PlayerDist + look));
                    if (curv < 0.0008f) continue;
                    float cornerV = Mathf.Sqrt(9.81f * Mathf.Tan(0.68f) / curv) * 3.6f;
                    float cv = cornerV / 3.6f;
                    float reach = Mathf.Sqrt(Mathf.Max(cv * cv + 2f * 7.5f * look, 0f)) * 3.6f;
                    target = Mathf.Min(target, Mathf.Max(cornerV, reach));
                }
                target *= 0.85f; // autopilot pace below AI skill, human-ish
                float wantLat = Mathf.Clamp(-rm.Track.CurvatureAt(rm.PlayerDist + 40f) * 300f, -3.4f, 3.4f);
                float lookAhead = Mathf.Clamp(16f + rm.Player.SpeedKmh / 3.6f * 0.62f, 24f, 68f);
                float x, y, z, th;
                rm.Track.Sample(rm.PlayerDist + lookAhead, wantLat, out x, out y, out z, out th);
                float desired = Mathf.Atan2(x - rm.Player.X, z - rm.Player.Z);
                float dh = Mathf.DeltaAngle(rm.Player.Heading * Mathf.Rad2Deg,
                                            desired * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                float steer = Mathf.Clamp(dh * 3.6f - rm.Player.LeanVel * 0.18f, -1f, 1f);
                bool gas = rm.Player.SpeedKmh < target - 4f && Mathf.Abs(dh) < 0.55f;
                bool brake = rm.Player.SpeedKmh > target + 2f;
                rm.Tick(dt, gas, brake, steer);
                simT += dt;
                if (simT < 121f && (int)(simT * 60f) % 300 == 0)
                    sb.AppendLine("TRACE t=" + simT.ToString("0") + " dist=" + rm.PlayerDist.ToString("0")
                        + " kmh=" + rm.Player.SpeedKmh.ToString("0") + " target=" + target.ToString("0")
                        + " lat=" + rm.Player.Lat.ToString("0.0")
                        + " leanDeg=" + (rm.Player.Lean * Mathf.Rad2Deg).ToString("0")
                        + " steer=" + steer.ToString("0.00") + " dhDeg=" + (dh * Mathf.Rad2Deg).ToString("0")
                        + " crashed=" + rm.Player.Crashed + " pos=P" + rm.PlayerPosition());
                if (rm.Player.OffTrack) playerOff += dt;
                if (simT > 20f)
                { posMin = Mathf.Min(posMin, rm.PlayerPosition());
                  posMax = Mathf.Max(posMax, rm.PlayerPosition()); }
            }
            sb.AppendLine("RACESIM state=" + rm.RaceState + " simT=" + simT.ToString("0")
                + "s playerFinish=" + rm.PlayerFinishTime.ToString("0.0")
                + " pos=P" + rm.PlayerPosition() + " posRange=P" + posMin + "-P" + posMax
                + " bestLap=" + rm.BestLap.ToString("0.0")
                + " laps=" + string.Join(",", rm.LapTimes.ConvertAll(t => t.ToString("0.0")).ToArray())
                + " crashes=" + rm.CrashCount + " penalty=" + rm.PenaltyTotal.ToString("0")
                + " playerOffTrack=" + playerOff.ToString("0.0") + "s contacts=" + rm.ContactCount);
            float aiOff = 0f; int ot = 0, df = 0, av = 0, ms = 0, fin = 0;
            foreach (var r in rm.Rivals)
            {
                aiOff += r.OffTrackTime; ot += r.Overtakes; df += r.Defends;
                av += r.Avoids; ms += r.Mistakes; if (r.Finished) fin++;
                sb.AppendLine("RACESIM " + r.Code + " " + r.Name
                    + " prog=" + r.Progress.ToString("0") + "m finished=" + r.Finished
                    + " finishT=" + (r.FinishTime > 0f ? r.FinishTime.ToString("0.0") : "-")
                    + " bestLap=" + (r.BestLap > 0f ? r.BestLap.ToString("0.0") : "-")
                    + " overtakes=" + r.Overtakes + " defends=" + r.Defends
                    + " avoids=" + r.Avoids + " mistakes=" + r.Mistakes
                    + " offTrack=" + r.OffTrackTime.ToString("0.0") + "s");
            }
            sb.AppendLine("RACESIM aiFinished=" + fin + "/10 aiOffTrackTotal=" + aiOff.ToString("0.0")
                + "s overtakes=" + ot + " defends=" + df + " avoids=" + av + " mistakes=" + ms);
            var rows = rm.BuildResults();
            var order = new System.Collections.Generic.List<string>();
            foreach (var r in rows) order.Add(r.Code);
            sb.AppendLine("RACESIM resultsOrder=" + string.Join(" ", order.ToArray()));
            sb.Insert(0, "RACESIM track=" + Gameplay.ProgressStore.TrackNames[trackId]
                + " lap=" + track.LapLength.ToString("0") + "m\n");
            string result = sb.ToString();
            Debug.Log("[ApexLean] RACESIM SELF-TEST\n" + result);
            System.IO.File.WriteAllText(outFile, result);
        }

        /// Stage C logic proof: coastal geometry, garage persistence,
        /// progress/best-lap/points/history/leaderboard ordering.
        public static void StageCTest()
        {
            var sb = new System.Text.StringBuilder();
            var t = Gameplay.CoastalTrack.Build();
            float maxCurv = 0f; int corners = 0;
            for (float d = 0; d < t.LapLength; d += 8f)
            {
                float c = Mathf.Abs(t.CurvatureAt(d));
                maxCurv = Mathf.Max(maxCurv, c);
                if (c > 0.006f) corners++;
            }
            float minSep = float.MaxValue;
            int n = t.Points.Count;
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
            {
                int cd = Mathf.Min(Mathf.Abs(i - j), n - Mathf.Abs(i - j));
                if (cd <= 40) continue;
                float dx = t.Points[i][0] - t.Points[j][0];
                float dz = t.Points[i][2] - t.Points[j][2];
                minSep = Mathf.Min(minSep, Mathf.Sqrt(dx * dx + dz * dz));
            }
            float minCornerKmh = Mathf.Sqrt(9.81f * Mathf.Tan(0.80f) / maxCurv) * 3.6f;
            sb.AppendLine("TRACK2 lap=" + t.LapLength.ToString("0") + "m points=" + n
                + " maxCurv=" + maxCurv.ToString("0.0000")
                + " minCornerKmh=" + minCornerKmh.ToString("0")
                + " cornerSamples=" + corners
                + " minSectionSep=" + minSep.ToString("0") + "m");
            // garage persistence round-trip
            Gameplay.GarageConfig.Load();
            int oldL = Gameplay.GarageConfig.Livery, oldN = Gameplay.GarageConfig.NumberIdx;
            Gameplay.GarageConfig.Livery = 4; Gameplay.GarageConfig.Suit = 3;
            Gameplay.GarageConfig.Helmet = 5; Gameplay.GarageConfig.NumberIdx = 4;
            Gameplay.GarageConfig.Save();
            sb.AppendLine("GARAGE saved livery=" + Gameplay.GarageConfig.LiveryNames[Gameplay.GarageConfig.Livery]
                + " suit=" + Gameplay.GarageConfig.SuitNames[Gameplay.GarageConfig.Suit]
                + " helmet=" + Gameplay.GarageConfig.HelmetNames[Gameplay.GarageConfig.Helmet]
                + " number=" + Gameplay.GarageConfig.Number
                + " prefsLivery=" + PlayerPrefs.GetInt("garage_livery", -1)
                + " prefsNumber=" + PlayerPrefs.GetInt("garage_number", -1)
                + " liveries=" + Gameplay.GarageConfig.LiveryColors.Length
                + " numbers=" + string.Join(",", System.Array.ConvertAll(
                    Gameplay.GarageConfig.Numbers, x => x.ToString())));
            Gameplay.GarageConfig.Livery = oldL; Gameplay.GarageConfig.NumberIdx = oldN;
            Gameplay.GarageConfig.Suit = 0; Gameplay.GarageConfig.Helmet = 0;
            Gameplay.GarageConfig.Save();
            // progress store on test prefix (real profile untouched)
            Gameplay.ProgressStore.Prefix = "testprog_";
            Gameplay.ProgressStore.ClearAll();
            bool pb1 = Gameplay.ProgressStore.RecordLap(1, 0, 99.31f);
            bool pb2 = Gameplay.ProgressStore.RecordLap(1, 0, 101.0f);
            bool pb3 = Gameplay.ProgressStore.RecordLap(1, 0, 98.04f);
            Gameplay.ProgressStore.RecordLap(0, 2, 105.87f);
            Gameplay.ProgressStore.RecordRace(1, 0, 1, 98.04f);
            Gameplay.ProgressStore.RecordRace(0, 1, 3, 107.42f);
            Gameplay.ProgressStore.RecordRace(1, 2, 1, 98.04f); // TT: no points/win
            var board = Gameplay.ProgressStore.Leaderboard(1);
            var order = new System.Collections.Generic.List<string>();
            foreach (var r in board) order.Add(r.Name + "=" + r.Time.ToString("0.0") + (r.IsPlayer ? "*" : ""));
            sb.AppendLine("PROGRESS pb=" + pb1 + "/" + pb2 + "/" + pb3
                + " bestT2Quick=" + Gameplay.ProgressStore.BestLap(1, 0).ToString("0.00")
                + " bestT1TT=" + Gameplay.ProgressStore.BestLap(0, 2).ToString("0.00")
                + " races=" + Gameplay.ProgressStore.Races
                + " wins=" + Gameplay.ProgressStore.Wins
                + " podiums=" + Gameplay.ProgressStore.Podiums
                + " points=" + Gameplay.ProgressStore.ChampPoints + " (25+16, TT excluded)"
                + " history=" + Gameplay.ProgressStore.History().Count);
            sb.AppendLine("LEADERBOARD track2 " + string.Join(" ", order.ToArray()));
            Gameplay.ProgressStore.ClearAll();
            Gameplay.ProgressStore.Prefix = "prog_";
            string result = sb.ToString();
            Debug.Log("[ApexLean] STAGEC SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/stagec-selftest.txt", result);
        }

        /// Stage D logic proof: championship points/standings/save-resume/
        /// reset, weather grip (brake distance + slide + lean measured),
        /// difficulty AI pace, qualifying grid slot + grid placement,
        /// replay record/playback interpolation.
        public static void StageDTest()
        {
            var sb = new System.Text.StringBuilder();
            float dt = 1f / 120f;

            // ---- championship sim: 6 rounds, rotating orders ----
            Gameplay.ChampStore.Prefix = "testchamp_";
            Gameplay.ChampStore.Reset();
            Gameplay.ChampStore.StartSeason();
            string[][] orders =
            {
                new[] { "BLU", "YOU", "YEL", "GRN", "PUR", "TEA", "ORG", "PNK", "WHT", "BLK", "LIM" },
                new[] { "YOU", "GRN", "BLU", "YEL", "TEA", "PUR", "PNK", "ORG", "LIM", "WHT", "BLK" },
                new[] { "YEL", "BLU", "YOU", "PUR", "GRN", "ORG", "TEA", "WHT", "PNK", "LIM", "BLK" },
                new[] { "YOU", "BLU", "GRN", "YEL", "ORG", "PUR", "TEA", "PNK", "BLK", "LIM", "WHT" },
                new[] { "GRN", "YOU", "BLU", "TEA", "YEL", "PUR", "ORG", "LIM", "PNK", "WHT", "BLK" },
                new[] { "YOU", "YEL", "BLU", "GRN", "PUR", "TEA", "ORG", "PNK", "WHT", "BLK", "LIM" },
            };
            int gainedTotal = 0;
            for (int i = 0; i < 6; i++)
            {
                int g = Gameplay.ChampStore.RecordRound(
                    new System.Collections.Generic.List<string>(orders[i]));
                gainedTotal += g;
                sb.AppendLine("CHAMP R" + (i + 1) + " " + Gameplay.ChampStore.Calendar[i].Name
                    + " track=" + Gameplay.ProgressStore.TrackNames[Gameplay.ChampStore.Calendar[i].Track]
                    + " laps=" + Gameplay.ChampStore.Calendar[i].Laps
                    + " env=" + Gameplay.EnvConfig.TimeNames[Gameplay.ChampStore.Calendar[i].Time]
                    + "/" + Gameplay.EnvConfig.WeatherNames[Gameplay.ChampStore.Calendar[i].Weather]
                    + " playerPts+" + g + " total=" + Gameplay.ChampStore.Points("YOU")
                    + " next=" + Gameplay.ChampStore.NextRound);
                if (i == 2) // save/resume proof: state lives in PlayerPrefs
                    sb.AppendLine("CHAMP resumeCheck active=" + Gameplay.ChampStore.Active
                        + " nextRound=" + Gameplay.ChampStore.NextRound
                        + " ptsYOU=" + Gameplay.ChampStore.Points("YOU")
                        + " log=" + string.Join(" | ", Gameplay.ChampStore.RoundLog().ToArray()));
            }
            var standings = Gameplay.ChampStore.Standings();
            var sOrder = new System.Collections.Generic.List<string>();
            int ptsSum = 0;
            foreach (var r in standings) { sOrder.Add(r.Code + "=" + r.Points); ptsSum += r.Points; }
            sb.AppendLine("CHAMP finished=" + Gameplay.ChampStore.Finished
                + " champion=" + Gameplay.ChampStore.Champion.Code
                + " " + Gameplay.ChampStore.Champion.Points + "pts"
                + " playerTotal=" + Gameplay.ChampStore.Points("YOU")
                + " gainedSum=" + gainedTotal
                + " allPtsSum=" + ptsSum + " (expect 6*130=780)"
                + " standings=" + string.Join(" ", sOrder.ToArray()));
            Gameplay.ChampStore.Reset();
            sb.AppendLine("CHAMP afterReset active=" + Gameplay.ChampStore.Active
                + " ptsYOU=" + Gameplay.ChampStore.Points("YOU")
                + " next=" + Gameplay.ChampStore.NextRound);
            Gameplay.ChampStore.Prefix = "champ_";

            // ---- weather grip measured: brake 200->50, slide, lean ----
            foreach (int wx in new[] { 0, 1, 2 })
            {
                float grip = Gameplay.EnvConfig.GripScale[wx];
                var p = new Core.MotorcyclePhysics();
                p.WeatherGrip = grip; p.SpeedKmh = 200f; p.Gear = 5;
                float dist = 0f, t = 0f;
                while (p.SpeedKmh > 50f && t < 12f)
                { p.Step(dt, false, true); dist += p.SpeedKmh / 3.6f * dt; t += dt; }
                var p2 = new Core.MotorcyclePhysics();
                p2.WeatherGrip = grip; p2.SpeedKmh = 110f; p2.Gear = 3; p2.Steer = 1f;
                float maxLean = 0f;
                for (int i = 0; i < 240; i++)
                { p2.Step(dt, true, false); maxLean = Mathf.Max(maxLean, Mathf.Abs(p2.Lean)); }
                var p3 = new Core.MotorcyclePhysics();
                p3.WeatherGrip = grip; p3.SpeedKmh = 110f; p3.Gear = 3;
                float slidePeak = 0f;
                for (int i = 0; i < 180; i++)
                { p3.Lean = 0.96f; p3.Step(dt, true, false); slidePeak = Mathf.Max(slidePeak, p3.Slide); }
                sb.AppendLine("WEATHER " + Gameplay.EnvConfig.WeatherNames[wx]
                    + " grip=" + grip.ToString("0.00")
                    + " brake200to50=" + dist.ToString("0.0") + "m/" + t.ToString("0.00") + "s"
                    + " maxLeanDeg=" + (maxLean * Mathf.Rad2Deg).ToString("0.0")
                    + " slidePeak=" + slidePeak.ToString("0.00")
                    + " gripF=" + p.GripF.ToString("0.00"));
            }

            // ---- difficulty AI pace: 90 s sim on Jerez per level ----
            var track = LoadTrack();
            foreach (int diff in new[] { 0, 1, 2 })
            {
                Gameplay.Difficulty.Idx = diff;
                var rivals = Core.RivalAI.CreateGrid();
                Gameplay.Difficulty.Apply(rivals);
                var traffic = new System.Collections.Generic.List<Core.RivalAI.Traffic>();
                float off = 0f; int ot = 0;
                for (int i = 0; i < 90 * 60; i++)
                {
                    traffic.Clear();
                    foreach (var r in rivals)
                        traffic.Add(new Core.RivalAI.Traffic { Dist = r.Dist, Lat = r.Lat, SpeedKmh = r.SpeedKmh });
                    foreach (var r in rivals) r.Step(1f / 60f, track, traffic);
                }
                float avgDist = 0f, bestDist = 0f;
                foreach (var r in rivals)
                { avgDist += r.Progress; bestDist = Mathf.Max(bestDist, r.Progress); off += r.OffTrackTime; ot += r.Overtakes; }
                sb.AppendLine("DIFFICULTY " + Gameplay.Difficulty.Names[diff]
                    + " pace=" + Gameplay.Difficulty.Pace[diff].ToString("0.000")
                    + " aggression=" + Gameplay.Difficulty.Aggression[diff].ToString("0.00")
                    + " aiAvgDist90s=" + (avgDist / rivals.Length).ToString("0") + "m"
                    + " aiBestDist=" + bestDist.ToString("0") + "m"
                    + " overtakes=" + ot + " offTrack=" + off.ToString("0.0") + "s");
            }
            Gameplay.Difficulty.Idx = 1;

            // ---- qualifying grid slot + placement ----
            Gameplay.EnvConfig.WeatherIdx = 0; Gameplay.Difficulty.Idx = 1;
            foreach (float best in new[] { 102.5f, 104.21f, 106.5f, 112f, -1f })
                sb.AppendLine("QUALI best=" + best.ToString("0.00")
                    + " slot=P" + Gameplay.QualiStore.GridSlotFor(best, 0)
                    + " poleBench=" + Gameplay.QualiStore.BenchTime(0, 0).ToString("0.00"));
            Gameplay.QualiStore.Save(3, 0, 104.21f);
            sb.AppendLine("QUALI saved slotForJerez=P" + Gameplay.QualiStore.SlotFor(0)
                + " slotForPantai=P" + Gameplay.QualiStore.SlotFor(1) + " (default)");
            Gameplay.QualiStore.Consume();
            var go = new GameObject("StageDTest");
            var rm = go.AddComponent<Gameplay.RaceManager>();
            rm.Track = track; rm.TrackId = 0; rm.RecordProgress = false;
            rm.GridSlot = 3; rm.StartRace(Gameplay.RaceManager.Mode.Quick);
            sb.AppendLine("GRID slotP3 playerDist=" + rm.PlayerDist.ToString("0")
                + " lat=" + rm.Player.Lat.ToString("0.0")
                + " pos=P" + rm.PlayerPosition()
                + " rivalSlots=" + string.Join(",", System.Array.ConvertAll(rm.Rivals,
                    r => r.StartDist.ToString("0"))));
            rm.GridSlot = 9; rm.Qualifying = true; rm.CustomLaps = 3;
            rm.StartRace(Gameplay.RaceManager.Mode.Quick);
            sb.AppendLine("QUALI mode rivals=" + rm.ActiveRivals + " laps=" + rm.TotalLaps
                + " grid=" + rm.GridSize);
            rm.Qualifying = false; rm.CustomLaps = 0;

            // ---- replay record + playback interpolation ----
            rm.StartRace(Gameplay.RaceManager.Mode.Quick);
            rm.Countdown = 0f; rm.RaceState = Gameplay.RaceManager.State.Racing;
            rm.PlacePlayerAtDist(900f, 0f); rm.PlayerDist = 900f;
            rm.Player.SpeedKmh = 150f; rm.Player.Gear = 4;
            for (int i = 0; i < rm.Rivals.Length; i++)
            {
                rm.Rivals[i].Dist = 900f + 30f - i * 9f;
                rm.Rivals[i].Lat = i % 2 == 0 ? -2.2f : 2.2f;
                rm.Rivals[i].SpeedKmh = 140f; rm.Rivals[i].LaunchDelay = 0f;
            }
            for (int i = 0; i < 20 * 60; i++)
            {
                float lookAhead = Mathf.Clamp(16f + rm.Player.SpeedKmh / 3.6f * 0.62f, 24f, 68f);
                float x, y, z, th;
                rm.Track.Sample(rm.PlayerDist + lookAhead, 0f, out x, out y, out z, out th);
                float desired = Mathf.Atan2(x - rm.Player.X, z - rm.Player.Z);
                float dh = Mathf.DeltaAngle(rm.Player.Heading * Mathf.Rad2Deg,
                    desired * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                float steer = Mathf.Clamp(dh * 3f - rm.Player.LeanVel * 0.22f, -1f, 1f);
                float target = 250f;
                for (float look = 20f; look <= 200f; look += 20f)
                {
                    float curv = Mathf.Abs(rm.Track.CurvatureAt(rm.PlayerDist + look));
                    if (curv < 0.0008f) continue;
                    float cornerV = Mathf.Sqrt(9.81f * Mathf.Tan(0.68f) / curv) * 3.6f;
                    float cv = cornerV / 3.6f;
                    float reach = Mathf.Sqrt(Mathf.Max(cv * cv + 2f * 7.5f * look, 0f)) * 3.6f;
                    target = Mathf.Min(target, Mathf.Max(cornerV, reach));
                }
                rm.Tick(1f / 60f, rm.Player.SpeedKmh < target - 4f,
                    rm.Player.SpeedKmh > target + 2f, steer);
            }
            var rDist = new float[10]; var rLat = new float[10]; var rSpeed = new float[10];
            Vector3 pos0, posMid, posEnd; float h0, hMid, hEnd, l0, lMid, lEnd;
            float sp0, spMid, spEnd, pd0, pdMid, pdEnd;
            Gameplay.ReplayStore.Sample(0f, out pos0, out h0, out l0, out sp0, out pd0, rDist, rLat, rSpeed);
            float rival0At0 = rDist[0];
            Gameplay.ReplayStore.Sample(Gameplay.ReplayStore.Duration * 0.5f,
                out posMid, out hMid, out lMid, out spMid, out pdMid, rDist, rLat, rSpeed);
            Gameplay.ReplayStore.Sample(Gameplay.ReplayStore.Duration,
                out posEnd, out hEnd, out lEnd, out spEnd, out pdEnd, rDist, rLat, rSpeed);
            sb.AppendLine("REPLAY frames=" + Gameplay.ReplayStore.Frames.Count
                + " duration=" + Gameplay.ReplayStore.Duration.ToString("0.0") + "s"
                + " pDist " + pd0.ToString("0") + "->" + pdMid.ToString("0")
                + "->" + pdEnd.ToString("0")
                + " speedMid=" + spMid.ToString("0") + "kmh leanMidDeg="
                + (lMid * Mathf.Rad2Deg).ToString("0")
                + " rival0Dist " + rival0At0.ToString("0") + "->" + rDist[0].ToString("0")
                + " posFinite=" + (!float.IsNaN(posMid.x) && !float.IsNaN(posEnd.z))
                + " monotonic=" + (pd0 < pdMid && pdMid < pdEnd));
            string result = sb.ToString();
            Debug.Log("[ApexLean] STAGED SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/staged-selftest.txt", result);
        }


        /// Stage E: perf adaptation rule, frame pacing cap, pause edge
        /// cases, full flow state machine, persistence round-trips,
        /// sim tick cost benchmark (editor CPU, not device).
        public static void StageETest()
        {
            var sb = new System.Text.StringBuilder();
            int streak;
            int t = Gameplay.PerfManager.AdaptTier(0, 25f, 0, out streak);
            sb.AppendLine("PERF slow25ms tier0->" + t + " (expect 1)");
            t = Gameplay.PerfManager.AdaptTier(3, 40f, 0, out streak);
            sb.AppendLine("PERF slow40ms tier3->" + t + " (expect 3 cap)");
            t = Gameplay.PerfManager.AdaptTier(2, 16f, 0, out streak);
            sb.AppendLine("PERF ok16ms tier2->" + t + " streak=" + streak + " (expect 2/0)");
            t = Gameplay.PerfManager.AdaptTier(2, 10f, 0, out streak);
            int t2 = Gameplay.PerfManager.AdaptTier(t, 10f, streak, out streak);
            sb.AppendLine("PERF fast10ms tier2->" + t + "->" + t2 + " (expect 2->1 hysteresis)");
            t = Gameplay.PerfManager.AdaptTier(0, 9f, 5, out streak);
            sb.AppendLine("PERF fast tier0->" + t + " (expect 0 floor)");
            foreach (var td in Gameplay.PerfManager.Tiers)
                sb.AppendLine("PERF tier " + td.Name + " scale=" + td.Scale.ToString("0.00")
                    + " shadow=" + td.ShadowDist.ToString("0") + "m casc=" + td.Cascades
                    + " res=" + td.ShadowRes + " rain=" + td.RainRate.ToString("0")
                    + " spray=" + td.SprayRate.ToString("0") + " cull=" + td.CullDist.ToString("0")
                    + " far=" + td.FarClip.ToString("0"));
            int savedMode = PlayerPrefs.GetInt("perf_mode", 0);
            Gameplay.PerfConfig.ModeIdx = 3; Gameplay.PerfConfig.Save();
            Gameplay.PerfConfig.Reload();
            sb.AppendLine("PERF persist mode=" + Gameplay.PerfConfig.Names[Gameplay.PerfConfig.ModeIdx]
                + " manualTier=" + Gameplay.PerfConfig.ManualTier + " (expect HEMAT/2)");
            PlayerPrefs.SetInt("perf_mode", savedMode); PlayerPrefs.Save();
            Gameplay.PerfConfig.Reload();

            var track = LoadTrack();
            var go = new GameObject("StageETest");
            var rm = go.AddComponent<Gameplay.RaceManager>();
            rm.Track = track; rm.TrackId = 0; rm.RecordProgress = false;
            Gameplay.Difficulty.Idx = 1;
            Gameplay.EnvConfig.TimeIdx = 0; Gameplay.EnvConfig.WeatherIdx = 0;

            // flow: menu -> countdown -> pause-in-countdown -> resume -> GO
            rm.SetupGridPreview();
            sb.AppendLine("FLOW menu state=" + rm.RaceState + " grid=" + rm.GridSize);
            rm.Qualifying = true; rm.CustomLaps = 3; rm.GridSlot = 9;
            rm.StartRace(Gameplay.RaceManager.Mode.Quick);
            sb.AppendLine("FLOW quali state=" + rm.RaceState + " rivals=" + rm.ActiveRivals
                + " laps=" + rm.TotalLaps + " countdown=" + rm.Countdown.ToString("0.00"));
            float cd0 = rm.Countdown;
            rm.Tick(0.5f, true, false, 0f);
            rm.SetPaused(true);
            float cdP = rm.Countdown;
            rm.Tick(1f, true, false, 0f); // must be frozen
            sb.AppendLine("FLOW pauseCountdown state=" + rm.RaceState
                + " cd " + cd0.ToString("0.00") + "->" + cdP.ToString("0.00")
                + " frozen=" + (rm.Countdown == cdP));
            rm.SetPaused(false);
            sb.AppendLine("FLOW resumeCountdown state=" + rm.RaceState);
            for (int i = 0; i < 400 && rm.RaceState == Gameplay.RaceManager.State.Countdown; i++)
                rm.Tick(1f / 60f, true, false, 0f);
            sb.AppendLine("FLOW afterCountdown state=" + rm.RaceState + " raceT=" + rm.RaceTime.ToString("0.00"));

            // pacing: normal frame = 2 steps @120Hz; huge hitch capped
            rm.Tick(1f / 60f, true, false, 0f);
            int steps60 = rm.StepsLastFrame;
            rm.Tick(0.25f, true, false, 0f);
            sb.AppendLine("PACING steps@60fps=" + steps60 + " steps@250msHitch=" + rm.StepsLastFrame
                + " dropped=" + rm.DroppedTime.ToString("0.000") + "s (expect 2, <=8, >0)");

            // pause during crash: timer frozen, resume respawns
            rm.PlacePlayerAtDist(900f, 0f); rm.PlayerDist = 900f;
            rm.Player.SpeedKmh = 120f; rm.Player.Lean = 0.9f; rm.Player.Crashed = true;
            rm.BeginCrash();
            rm.Tick(0.2f, false, false, 0f);
            float ct = rm.CrashTimer;
            rm.SetPaused(true); rm.Tick(1f, false, false, 0f);
            sb.AppendLine("FLOW pauseCrash state=" + rm.RaceState + " crashTimerFrozen="
                + (rm.CrashTimer == ct) + " crashes=" + rm.CrashCount);
            rm.SetPaused(false);
            for (int i = 0; i < 400 && rm.Player.Crashed; i++) rm.Tick(1f / 60f, false, false, 0f);
            sb.AppendLine("FLOW crashRespawn crashed=" + rm.Player.Crashed
                + " penalty=" + rm.PenaltyTotal.ToString("0") + " kmh=" + rm.Player.SpeedKmh.ToString("0"));

            // restart resets everything
            rm.StartRace(Gameplay.RaceManager.Mode.Quick);
            sb.AppendLine("FLOW restart state=" + rm.RaceState + " lap=" + rm.Lap
                + " penalty=" + rm.PenaltyTotal.ToString("0") + " crashes=" + rm.CrashCount
                + " replayFrames=" + Gameplay.ReplayStore.Frames.Count);

            // weather switch grip + track2 geometry sanity
            foreach (int wx in new[] { 0, 1, 2 })
            {
                Gameplay.EnvConfig.WeatherIdx = wx;
                rm.StartRace(Gameplay.RaceManager.Mode.Quick);
                sb.AppendLine("FLOW weather " + Gameplay.EnvConfig.WeatherNames[wx]
                    + " playerGrip=" + rm.Player.WeatherGrip.ToString("0.00"));
            }
            Gameplay.EnvConfig.WeatherIdx = 0;
            var coastal = Gameplay.CoastalTrack.Build();
            rm.Track = coastal; rm.TrackId = 1;
            rm.StartRace(Gameplay.RaceManager.Mode.Quick);
            sb.AppendLine("FLOW trackSwitch PantaiSenja lap=" + coastal.LapLength.ToString("0")
                + " state=" + rm.RaceState + " slot=P" + rm.GridSlot);

            // full flow: race -> results -> replay -> champ next round
            rm.Track = track; rm.TrackId = 0; rm.Qualifying = false;
            rm.ChampRound = 0; rm.CustomLaps = 3; rm.GridSlot = 9;
            Gameplay.ChampStore.Prefix = "testchampE_"; Gameplay.ChampStore.Reset();
            Gameplay.ChampStore.StartSeason();
            rm.StartRace(Gameplay.RaceManager.Mode.Quick);
            rm.Countdown = 0f; rm.RaceState = Gameplay.RaceManager.State.Racing;
            // drive 20 s autopilot-lite so replay has real frames
            for (int i = 0; i < 20 * 60; i++)
            {
                float lookAhead = Mathf.Clamp(16f + rm.Player.SpeedKmh / 3.6f * 0.62f, 24f, 68f);
                float x, y, z, th;
                rm.Track.Sample(rm.PlayerDist + lookAhead, 0f, out x, out y, out z, out th);
                float desired = Mathf.Atan2(x - rm.Player.X, z - rm.Player.Z);
                float dh = Mathf.DeltaAngle(rm.Player.Heading * Mathf.Rad2Deg,
                    desired * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                float steer = Mathf.Clamp(dh * 3f - rm.Player.LeanVel * 0.22f, -1f, 1f);
                rm.Tick(1f / 60f, rm.Player.SpeedKmh < 150f, rm.Player.SpeedKmh > 170f, steer);
            }
            sb.AppendLine("FLOW driven20s dist=" + rm.PlayerDist.ToString("0")
                + " replayFrames=" + Gameplay.ReplayStore.Frames.Count
                + " replayDur=" + Gameplay.ReplayStore.Duration.ToString("0.0")
                + " hasReplay=" + Gameplay.ReplayStore.Has);
                        Vector3 rp; float rh, rl, rs, rpd;
            var rd = new float[10]; var rlat = new float[10]; var rsp = new float[10];
            Gameplay.ReplayStore.Sample(Gameplay.ReplayStore.Duration * 0.5f,
                out rp, out rh, out rl, out rs, out rpd, rd, rlat, rsp);
            sb.AppendLine("FLOW replaySample midDist=" + rpd.ToString("0")
                + " speed=" + rs.ToString("0") + " finite=" + (!float.IsNaN(rp.x)));
            rm.QaForceResults();
            var rows = rm.BuildResults();
            var codes = new System.Collections.Generic.List<string>();
            foreach (var r in rows) codes.Add(r.Code);
            int gained = Gameplay.ChampStore.RecordRound(codes);
            sb.AppendLine("FLOW results rows=" + rows.Count + " order=" + string.Join(" ", codes.ToArray())
                + " champGained=" + gained + " champNext=" + Gameplay.ChampStore.NextRound
                + " nextRound=" + Gameplay.ChampStore.Calendar[Gameplay.ChampStore.NextRound].Name);
            int poolBefore = Gameplay.ReplayStore.PoolCount;
            Gameplay.ReplayStore.Clear();
            sb.AppendLine("FLOW replayPool before=" + poolBefore
                + " afterClear=" + Gameplay.ReplayStore.PoolCount + " (arrays recycled)");

            // persistence round-trips (test prefixes / restore after)
            Gameplay.ProgressStore.Prefix = "testprogE_"; Gameplay.ProgressStore.ClearAll();
            Gameplay.ProgressStore.RecordLap(0, 0, 107.5f);
            Gameplay.ProgressStore.RecordRace(0, 0, 2, 107.5f);
            sb.AppendLine("PERSIST progress best=" + Gameplay.ProgressStore.BestLap(0, 0).ToString("0.0")
                + " races=" + Gameplay.ProgressStore.Races + " wins=" + Gameplay.ProgressStore.Wins
                + " points=" + Gameplay.ProgressStore.ChampPoints);
            Gameplay.ProgressStore.ClearAll(); Gameplay.ProgressStore.Prefix = "prog_";
            Gameplay.ChampStore.Reset(); Gameplay.ChampStore.Prefix = "champ_";
            int gLiv = PlayerPrefs.GetInt("garage_livery", 0);
            Gameplay.GarageConfig.Livery = 3; Gameplay.GarageConfig.Save();
            Gameplay.GarageConfig.Livery = 0; Gameplay.GarageConfig.Reload();
            sb.AppendLine("PERSIST garage liveryReload=" + Gameplay.GarageConfig.Livery + " (expect 3)");
            PlayerPrefs.SetInt("garage_livery", gLiv); PlayerPrefs.Save();
            Gameplay.GarageConfig.Reload();

            // sim tick cost: 60 s of race sim at 120 Hz, editor CPU
            rm.Qualifying = false; rm.ChampRound = -1; rm.CustomLaps = 0; rm.GridSlot = 9;
            rm.StartRace(Gameplay.RaceManager.Mode.Quick);
            rm.Countdown = 0f; rm.RaceState = Gameplay.RaceManager.State.Racing;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int ticks = 60 * 120;
            for (int i = 0; i < ticks; i++) rm.Tick(1f / 120f, true, false, 0.3f);
            sw.Stop();
            double perTickUs = sw.Elapsed.TotalMilliseconds * 1000.0 / ticks;
            sb.AppendLine("SIMCOST ticks=" + ticks + " totalMs=" + sw.Elapsed.TotalMilliseconds.ToString("0")
                + " perTick120Hz=" + perTickUs.ToString("0.0") + "us"
                + " perFrame60fps2ticks=" + (perTickUs * 2).ToString("0.0") + "us (editor CPU)");
            Object.DestroyImmediate(go);
            string result = sb.ToString();
            Debug.Log("[ApexLean] STAGEE SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/stagee-selftest.txt", result);
        }


        /// Stage F: mountain geometry, sprint points/grid/record,
        /// rival lean clamp+smoothing, calendar/quali/leaderboard
        /// track-3 wiring.
        public static void StageFTest()
        {
            var sb = new System.Text.StringBuilder();
            var t = Gameplay.MountainTrack.Build();
            float maxCurv = 0f, minY = 1e9f, maxY = -1e9f;
            for (float d = 0f; d < t.LapLength; d += 8f)
                maxCurv = Mathf.Max(maxCurv, Mathf.Abs(t.CurvatureAt(d)));
            foreach (var q in t.Points) { minY = Mathf.Min(minY, q[1]); maxY = Mathf.Max(maxY, q[1]); }
            float minSec = 1e9f; int n = t.Points.Count;
            for (int i = 0; i < n; i++) for (int j = i + 50; j < n; j++)
            {
                if (Mathf.Min(j - i, n - (j - i)) < 50) continue;
                float dx = t.Points[i][0] - t.Points[j][0];
                float dz = t.Points[i][2] - t.Points[j][2];
                minSec = Mathf.Min(minSec, Mathf.Sqrt(dx * dx + dz * dz));
            }
            sb.AppendLine("GEOM lap=" + t.LapLength.ToString("0") + "m points=" + n
                + " maxCurv=" + maxCurv.ToString("0.0000")
                + " minRadius=" + (1f / maxCurv).ToString("0") + "m"
                + " cornerV=" + (Mathf.Sqrt(9.81f * Mathf.Tan(0.8f) / maxCurv) * 3.6f).ToString("0") + "kmh"
                + " minSectionDist=" + minSec.ToString("0") + "m"
                + " elev=" + minY.ToString("0") + ".." + maxY.ToString("0") + "m");

            // sprint points + grid draw bounds + quali priority
            sb.AppendLine("SPRINT points P1=" + Gameplay.SprintConfig.PointsFor(1)
                + " P2=" + Gameplay.SprintConfig.PointsFor(2)
                + " P9=" + Gameplay.SprintConfig.PointsFor(9)
                + " P11=" + Gameplay.SprintConfig.PointsFor(11) + " (expect 12/9/1/0)");
            int lo = 99, hi = 0;
            for (int i = 0; i < 200; i++)
            { int g = Gameplay.SprintConfig.DrawGridSlot(2); lo = Mathf.Min(lo, g); hi = Mathf.Max(hi, g); }
            sb.AppendLine("SPRINT gridDraw range=P" + lo + "..P" + hi + " (expect within P3..P9, no quali set)");
            Gameplay.QualiStore.Save(5, 2, 91.2f);
            sb.AppendLine("SPRINT gridFromQuali=P" + Gameplay.SprintConfig.DrawGridSlot(2) + " (expect P5)");
            Gameplay.QualiStore.Consume();

            // sprint race setup: 3 laps, full grid, record mode=4
            var go = new GameObject("StageFTest");
            var rm = go.AddComponent<Gameplay.RaceManager>();
            rm.Track = t; rm.TrackId = 2; rm.RecordProgress = false;
            Gameplay.Difficulty.Idx = 1;
            Gameplay.EnvConfig.TimeIdx = 0; Gameplay.EnvConfig.WeatherIdx = 0;
            rm.GridSlot = 5;
            rm.StartRace(Gameplay.RaceManager.Mode.Sprint);
            sb.AppendLine("SPRINT start laps=" + rm.TotalLaps + " rivals=" + rm.ActiveRivals
                + " grid=" + rm.GridSize + " slot=P" + rm.GridSlot
                + " state=" + rm.RaceState + " track=" + Gameplay.ProgressStore.TrackNames[rm.TrackId]);
            Gameplay.ProgressStore.Prefix = "testprogF_"; Gameplay.ProgressStore.ClearAll();
            Gameplay.ProgressStore.RecordLap(2, 4, 92.4f);
            Gameplay.ProgressStore.RecordRace(2, 4, 2, 92.4f);
            sb.AppendLine("SPRINT record best=" + Gameplay.ProgressStore.BestLap(2, 4).ToString("0.0")
                + " points=" + Gameplay.ProgressStore.ChampPoints + " (expect 92.4/9)"
                + " hist=" + Gameplay.ProgressStore.History()[0]);
            var board = Gameplay.ProgressStore.Leaderboard(2);
            sb.AppendLine("BOARD track2 rows=" + board.Count
                + " top=" + board[0].Name + " " + board[0].Time.ToString("0.0")
                + " playerIn=" + board.Exists(r => r.IsPlayer));
            Gameplay.ProgressStore.ClearAll(); Gameplay.ProgressStore.Prefix = "prog_";

            // rival lean: clamp, sign, smoothing settle (no snap)
            float leanTight = Gameplay.RivalLean.Target(t, 1370f, 200f);
            float leanSlow = Gameplay.RivalLean.Target(t, 1370f, 60f);
            float cur = 0f;
            for (int i = 0; i < 60; i++) cur = Gameplay.RivalLean.Smooth(cur, leanTight, 1f / 60f);
            float oneStep = Gameplay.RivalLean.Smooth(0f, leanTight, 1f / 60f);
            sb.AppendLine("RIVALLEAN tight200kmh=" + (leanTight * Mathf.Rad2Deg).ToString("0.0") + "deg"
                + " slow60kmh=" + (leanSlow * Mathf.Rad2Deg).ToString("0.0") + "deg"
                + " cap=" + (Gameplay.RivalLean.MaxLeanRad * Mathf.Rad2Deg).ToString("0") + "deg"
                + " oneStep=" + (oneStep * Mathf.Rad2Deg).ToString("0.0") + "deg"
                + " settled1s=" + (cur * Mathf.Rad2Deg).ToString("0.0") + "deg"
                + " sameSign=" + (Mathf.Sign(leanTight) == Mathf.Sign(leanSlow) || leanSlow == 0f));
            // max rival lean over a full lap at AI-ish speeds stays capped
            float maxLean = 0f;
            for (float d = 0f; d < t.LapLength; d += 16f)
                maxLean = Mathf.Max(maxLean, Mathf.Abs(Gameplay.RivalLean.Target(t, d, 240f)));
            sb.AppendLine("RIVALLEAN maxOverLap240kmh=" + (maxLean * Mathf.Rad2Deg).ToString("0.0") + "deg");

            // championship calendar + quali bench wiring for track 3
            var cal = Gameplay.ChampStore.Calendar;
            sb.AppendLine("CHAMP rounds=" + cal.Length
                + " R3=" + cal[2].Name + "/" + Gameplay.ProgressStore.TrackNames[cal[2].Track]
                + " R6=" + cal[5].Name + "/" + Gameplay.ProgressStore.TrackNames[cal[5].Track]
                + "/" + cal[5].Laps + "lap");
            sb.AppendLine("QUALI bench track2 pole=" + Gameplay.QualiStore.BenchTime(2, 0).ToString("0.0")
                + " P11slotForSlow=" + Gameplay.QualiStore.GridSlotFor(130f, 2)
                + " slotForPole=" + Gameplay.QualiStore.GridSlotFor(88f, 2));
            Object.DestroyImmediate(go);
            string result = sb.ToString();
            Debug.Log("[ApexLean] STAGEF SELF-TEST\n" + result);
            System.IO.File.WriteAllText("/tmp/stagef-selftest.txt", result);
        }

        [MenuItem("ApexLean/Create Main Scene")]
        public static void CreateMainScene()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);
            var go = new GameObject("GameBootstrap");
            go.AddComponent<Gameplay.GameBootstrap>();
            System.IO.Directory.CreateDirectory("Assets/Scenes");
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, Scenes[0]);
            Debug.Log("[ApexLean] scene created: " + Scenes[0]);
        }
    }
}
