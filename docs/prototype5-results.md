# Prototype 5 PCパーツ風ガチャ

2026-11-12。初期設定の反映とUnity Editorでの自動試験が完了。実顔・見た目は確認待ち。

## 実装

- [専用シーン](../Assets/Prototype5/Scenes/Prototype5.unity)に、CPU・メモリ・SSDのオリジナル2D図柄を表示する。
- [初期設定](../config/prototype5.json)はCPU 10％「レア」、メモリ60％「ノーマル」、SSD 30％「アンコモン」。
- 約1秒の顔検出で1回だけ抽選する。図柄を切り替えながら減速し、停止後は選ばれた図柄・名称・レア度を3秒表示する。
- 通常の顔退出では演出を最後まで続ける。通信途絶では表示と結果を消し、復旧後は開始判定からやり直す。

## 自動確認

Unity **6000.3.27f1** で **18件合格**。実行ID `20261112T030932Z-6948b27d` の `TestResults/runs/` 配下に `report.json` と `unity-tests.xml` を保存。

- **G01**。確定した3種類の図柄と名称、重複ID、設定や図柄の欠落・重複。
- **G02**。100通りすべての抽選割当と指定されたレア度、抽選1回、確定結果の保持、切断後の再抽選。
- **G03–G04**。初期設定と[試験用データ](../Assets/Prototype5/Tests/Editor/Fixtures/gacha-test.json)それぞれで3結果を指定。隔離した専用シーンとループバックUDPで、図柄・名称・レア度の表示、通常退出での完走、通信途絶からの復帰を確認。保存済みシーンの参照、フォント、1920×1080・1366×768・1280×800での寸法も確認。

```powershell
.\VerifyProject.cmd unity --test-filter InteractiveShowcase.Prototype5.Tests
```

## 実顔確認

[P3〜P5実顔確認](prototype3-5-review.md)で3案を順番に試す。P5では、図柄・名称・レア度の伝わり方と、切替から停止までの見え方を確認する。
