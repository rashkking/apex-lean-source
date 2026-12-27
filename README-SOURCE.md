# APEX LEAN — Unity Source (Private)

Fan-made motorcycle racing game, made by king yarrr. Bukan MotoGP resmi.
Target: Unity 6 (6000.3.31f1), WebGL, mobile browser, iPhone 13.

## Struktur
- `Assets/` — Scripts (Core/Gameplay/UI/Editor), Scenes/Main.unity,
  StreamingAssets (GLB + centerline), WebGLTemplates/ApexLean, Plugins/WebGL.
- `Packages/` — manifest.json + packages-lock.json (glTFast 6.10.1, uGUI 2.0.0).
- `ProjectSettings/` — termasuk ProjectVersion.txt 6000.3.31f1.
- `.github/workflows/unity-build.yml` — GameCI (butuh secrets Unity, jangan commit secret).

## Build
Unity Editor 6000.3.31f1 + Web Build Support, lisensi Personal.
Batchmode: `-executeMethod ApexLean.Editor.BuildScript.BuildWebGL`.
Hasil WebGL dipublish terpisah ke repo hosting publik
`rashkking/apex-lean-unity` (hanya build, bukan source).

## Aset + lisensi (atribusi wajib tampil di game)
- SuperGP v1 by SuperBiker — CC Attribution (debranded, livery Apex orisinal).
- Bike shape salvav2 — CC Attribution (debranded).
- Track Jerez centerline antoniopepe — CC Attribution.
- Rider + track Pantai Senja/Kabut Puncak: orisinal Apex Lean.

## Aturan
- Repo ini PRIVATE. Jangan commit: Library/, Temp/, Builds/, Logs/,
  UserSettings/, secret/lisensi, gambar background private personal
  (`private_menu_bg.jpg` — hanya build private lokal, tidak pernah di-commit).
- HD tanpa kompresi tekstur, landscape paksa, single-player.
