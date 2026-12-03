# 開発・検証の統一入口

リポジトリ内の `VerifyProject.cmd` を使用します。引数なしは `quick`。Python 3.11の専用venvと、Unity作業にはこのプロジェクトを開いたEditor／Unity CLIが必要です。カメラは開きません。

変更に応じた最小検証・失敗時の再開・人間への確認は [効率的な作業手順](efficient-development.md) を参照してください。
通常出力は1行の結果JSONです。途中経過が必要な場合だけ `--verbose` を指定します。詳細ログは常に保存します。

```powershell
.\VerifyProject.cmd tool-tests              # 検証・梱包ツールだけ
.\VerifyProject.cmd python-tests            # visionのPython試験だけ
.\VerifyProject.cmd repository              # Git対象・除外監査だけ
.\VerifyProject.cmd environment             # 環境診断だけ
.\VerifyProject.cmd report                  # 最新の保存済み結果だけ表示（再実行なし）
.\VerifyProject.cmd report --run <実行ID>    # 指定した保存済み結果
```

結果JSONの `category` は再開先の目安です。`passed`、`failure`、`failedSteps` と原本ログを優先し、分類だけで原因を断定しません。
`changedFiles:null` は比較情報がないことを示し、変更なしとは解釈しません。`report` コマンドの終了コード0は読取成功であり、保存済み試験の成功を意味しません。

```powershell
.\VerifyProject.cmd quick                    # Git監査、ツール試験、Python試験、環境診断
.\VerifyProject.cmd unity                    # 最新ソースを再コンパイルし、P0/P1のUnity試験
.\VerifyProject.cmd unity --test-filter InteractiveShowcase.Prototype2.Tests.SlotTests       # P2状態・設定のみ
.\VerifyProject.cmd unity --test-filter InteractiveShowcase.Prototype2.Tests.SlotSceneTests  # P2シーン・短い実UDPのみ
.\VerifyProject.cmd build --prototype 1      # P1 Developmentとソース・成果物の証跡
.\VerifyProject.cmd e2e --prototype 1        # 証跡を照合して人工通信の短時間試験
.\VerifyProject.cmd full --prototype 1       # quick → unity → build → e2e
.\VerifyProject.cmd e2e --prototype 1 --soak-seconds 600  # 必要な変更・配布前の10分試験
```

P0のビルド・通し試験は `--prototype 0`。Unity試験はフィルター未指定ならプロジェクト全体を実行します。`--test-filter` はUnity試験の対象名を絞る指定で、ビルド対象のprototype指定とは別です。P2の初期試作はEditorが対象で、P2ビルド・Player検証入口はまだありません。

## 実行条件と後始末

- 未保存シーン、Play中、他のテスト実行中では停止します。自動保存・他プロセスの強制終了はしません。
- Editorの再コンパイル完了を確認してから試験／ビルドを開始します。接続成功だけでは最新コードの検証と見なしません。
- Unity試験は一時的な空シーンから開始し、終了時に元の保存済みシーン構成・背景実行値を復元します。P1の保存済みシーンはPreviewSceneから無効状態で複製し、テストポート設定後に有効化します。元Sceneは保存・変更しません。
- Player試験は `TestResults/runs/<実行ID>/player/` へDevelopmentビルドをコピーし、コピー内だけで空きポートを設定します。元のビルド・リポジトリのconfigには触れません。
- 起動待ちは既定90秒。プロセス生存と異なるフレームを確認してからシナリオを開始します。`--startup-timeout` で上限指定可能。無条件の再試行はしません。
- 通し試験は既定設定専用です。mirrorX/flipY=true、smoothTime=.08、timeoutSeconds=.5、P1時間=1/2/1が異なる場合は事前条件エラーとして停止します。P1挨拶も既定文言を明示的に確認します。設定を黙って変更しません。
- 成否にかかわらず自分で開始したPlayer・人工送信プロセスを終了します。強制的に親プロセスを終了した場合やOS停止時の復元は保証しません。
- 同一プロジェクトへの別の編集・検証・ビルドを同時実行しないでください。途中でソースが変われば成功扱いにしません。

## 結果・証跡

`TestResults/runs/<UTC時刻-ID>/report.json` に対象commit、dirty状態、ファイルハッシュ、実行段階、経過時間、成否を保存します。Unity全件の `unity-tests.xml`、補助JSON、各コマンドログ、人工試験結果も同じ実行フォルダに集約します。Pipelineの補助JSONはdomain reload前の個別結果を欠く場合があるため、失敗詳細はXMLで確認します。生成物はGit対象外です。

ビルドには `Tools/build_evidence.py` が次を記録します。

1. 開始時に以前の成功証跡を無効化し、Assets/Packages/ProjectSettings/configとビルド処理の指紋を記録。
2. ビルド成功・設定コピー完了後、入力の不変性とビルド報告を確認し、配布対象全ファイルのSHA-256を確定。
3. 通し試験・梱包前に入力、報告、成果物の一致を再確認。旧形式で証跡のないビルドは再ビルドが必要。

Unityがビルド中に更新する4件のURP/PlayerSettingsは、事前バックアップと照合して復元します。既知の生成フィールドだけを許可し、それ以外の変更は上書きせず停止します。生成前後のファイルは `TestResults/build-backups/<ビルドID>/`、ハッシュはビルド証跡に残します。これは設定全体の無条件な巻き戻しではありません。

Releaseは**変更をcommitしてから**ビルドします。Releaseビルドと梱包時に同じclean commitが必要です。Developmentは未commitの内容もハッシュ付きで検証できます。

```powershell
# 変更レビュー・commit後
.\VerifyProject.cmd build --prototype 1 --release
.\VerifyProject.cmd package --prototype 1 --version <未使用の版番号>
```

既存ZIPは変更しません。旧ZIPの検査では `sourceBuildVerified:false` を表示し、CRC/SHA-256検査の成功とソース対応の証明を区別します。

## AIと人間の分担・比較

AIは再コンパイル、契約テスト、状態遷移、UDP、起動・終了、ビルド・ハッシュ照合を担当します。人間は実顔での反応時間、揺れ、読みやすさ、実カメラ連続動作、店頭の距離・照明・反射を確認します。自動成功を実顔受入へ転用しません。

改善前後は同一PC・同じ試験内容で3回程度測定します。総時間だけでなく、人の操作回数／操作時間、準備失敗の再試行数、原因特定までの時間を記録します。初回起動・コンパイル・ビルド・継続試験の時間を分離し、短時間試験から10分安定性を推定しません。
