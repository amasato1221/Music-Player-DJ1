# 説明書（PDF）の原稿

新しく DJ1 を使う人向けの説明書（Windows 版・Mac 版の PDF）の原稿です。リリースのたびに `tools/Dj1.ManualBuilder` がこのフォルダの `*.md`（この README を除く）を名前の順に読み、画面写真を入れて PDF にし、アプリに同梱します（docs/02_詳細設計書.md 9.3）。アプリでは「ヘルプ → 説明書（PDF）」で開きます。

PDF を作る部品は P1 の `tools/ManualBuilder` をそのまま使います（P1 は変更しない）。書き方も P1 の説明書と同じです。

## 書き方の決まり

- ふつうの Markdown で書きます。`#` の見出しは章（新しいページから始まり、目次に載る）、`##` は節（目次に載る）です

| 書き方 | 意味 |
|---|---|
| `::: windows` ～ `:::` | Windows 版だけに載せる |
| `::: mac` ～ `:::` | Mac 版だけに載せる（入れ子にはできない） |
| `::: screen 01_メイン画面 見出し` ～ `:::` | 画面写真を入れる。中の行は `番号 目印 説明`（目印の部品を番号付きの枠で囲む） |
| `{{Ctrl}}` `{{Alt}}` | Windows は Ctrl・Alt、Mac は ⌘・option |
| `{{OS}}` `{{版}}` | Windows／Mac、表紙と同じ版（例 1.0.0） |

- 目印は画面の部品の名前（axaml の `x:Name`）です。同じ名前の部品が複数あるとき（デッキ 1 と 2 の再生ボタンなど）は、画面の上・左のもの（デッキ 1 のもの）に枠を描きます
- 画面写真は自動のテスト `tests/Dj1.App.Tests/ManualScreenshotTests.cs` が撮ります（`TestResults/manual-shots/`）。写真の名前を足すときはそのテストも直します
- 原稿の番号が写真に写っていない部品を指していると、同じテスト（T-M22）が失敗します

## 手元で作るとき

```
dotnet test tests/Dj1.App.Tests --filter "FullyQualifiedName~ManualScreenshotTests"   # 画面写真を撮る
dotnet run --project tools/Dj1.ManualBuilder -c Release -- --platform windows --source docs/説明書 --images TestResults/manual-shots --pdf out/UserManual-Windows.pdf
```

Chrome（Windows は Edge でも可）が必要です。見つからないときは `--chrome` で場所を指定します。`--html` を付けると印刷前の HTML も保存します。
