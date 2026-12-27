# Apex Lean Unity (migrasi dari Three.js v4.1)

made by king yarrr😈 — fan-made, bukan MotoGP resmi. Versi Three.js yang
jalan TIDAK disentuh (`../apex-lean-html/`); ini proyek Unity paralel.

## Status jujur
Scaffold + port fondasi C# (fisika/AI/kamera/kontrol/HUD/rider pose).
Belum ada build sukses sampai Editor terpasang + lisensi Personal aktif
dan artefak build benar-benar dihasilkan. Lihat `../unity-migrasi-roadmap.md`.

## Struktur
- `Assets/Scripts/Core/` — fisika, AI, centerline, IK dua-tulang.
  Pure C# tanpa UnityEngine: bisa diuji headless, angka sama persis v4.1.
- `Assets/Scripts/Gameplay/` — bootstrap, race manager, chase camera,
  touch controls, rider pose kontak, loader GLB (glTFast).
- `Assets/Scripts/UI/` — HUD balap + menu.
- `Assets/Scripts/Editor/` — build WebGL/iOS headless + buat scene.
- `Assets/StreamingAssets/` — bike.glb, rider.glb, track.glb,
  centerline.json (aset HD asli v4.1, tanpa kompresi penurun kualitas).
- `Packages/manifest.json` — glTFast 6.10.1, Animation Rigging 1.3.1, uGUI.
- `.github/workflows/unity-build.yml` — GameCI unity-builder.

## Aset + lisensi (atribusi wajib, tampil di menu game)
- Bike: "DUCATI_MotoGP" shape by **salvav2**, CC Attribution (debranded).
- Track Jerez by **antoniopepe**, CC Attribution.
- Rider: original Blender, Apex Lean.
- SuperGP (CC BY) belum masuk: download butuh akun Sketchfab pengguna.

## Cara build
### Lokal (Linux VM ini)
1. Unity CLI: `~/workspace/tools/unity/bin/unity` (1.4.0 terpasang).
2. Editor 6000.3.31f1 + modul WebGL: unduhan 5,52 GB total
   (Editor 4,24 GB + WebGL 1,28 GB), disk bebas 140 GB.
3. Aktivasi lisensi Personal butuh akun Unity pengguna (OAuth):
   `unity auth login` lalu aktivasi Personal. Tanpa itu Editor menolak jalan.
4. Buat scene: menu ApexLean > Create Main Scene, atau batchmode
   `-executeMethod ApexLean.Editor.BuildScript.CreateMainScene`.
5. Build WebGL: `-executeMethod ApexLean.Editor.BuildScript.BuildWebGL`
   hasil di `Builds/WebGL/`, serve statis, uji di iPhone 13.

### GitHub Actions (GameCI)
Secret yang dibutuhkan pengguna di repo (jangan lewat chat):
`UNITY_LICENSE` (.ulf) ATAU `UNITY_EMAIL`+`UNITY_PASSWORD`+`UNITY_SERIAL`.
Target iOS jalan di macos-latest dan menghasilkan proyek Xcode;
signing/IPA tetap butuh akun Apple pengguna.

## Constraint yang dipertahankan
HD tanpa kompresi, landscape paksa, rider besar nempel jok/stang/footpeg,
kamera chase horizon stabil, made by king yarrr😈, handling v4.1
(lean=yaw, tidak berat/terbalik), aset legal + atribusi.

## Unity AI (evaluasi jujur, 2026-12-26)
- Pengguna berhasil login Unity via Google; akun TIDAK menunjukkan
  langganan berbayar (My Products: No subscriptions found).
- Keputusan pengguna: **Unity gratis saja dulu, tanpa free trial Unity AI.**
  Trial tidak dimulai dan tidak akan dimulai tanpa persetujuan eksplisit.
- Unity Personal gratis cukup untuk Editor + build WebGL/iOS.
- Unity AI Assistant/Generators butuh trial/langganan/kredit + Editor
  terpasang; belum aktif, tidak diklaim terhubung.
- Yang gratis dan sudah dipakai: Unity CLI 1.4.0 (bagian resmi Unity AI
  tooling). MCP Mode/plugin resmi gratis, butuh Editor berjalan + lisensi.
- Tim tetap: Muse + Codex/GPT + Gemini + GitHub + Blender + skill baru.

## SuperGP hero (Blender pipeline)
- SuperGP v1 by SuperBiker is licensed under Creative Commons Attribution.
- Diunduh legal via akun pengguna; 53.918 tri, tekstur 2k, 19,6 MB.
- Blender 4.2.9: inspeksi (panjang 2,03 m, lebar 0,66 m, tinggi 1,15 m,
  tanah y=0, depan +X), debrand logo resmi (HRC/Mobil1/Michelin/dll)
  jadi livery hitam-merah Apex orisinal, split rim/brake/tyre jadi pivot
  `front_wheel` (axle 0,72/0,286) + `rear_wheel` (-0,716/0,307),
  rotasi forward +Z Unity, ekspor `supergp_hero.glb` 18,3 MB.
- Jadi motor hero pemain di Unity; rival tetap bike v4.1 (performa).
- Kontak rider disesuaikan (jok/grip/peg terukur), verifikasi visual
  final menunggu tangkapan Editor.
