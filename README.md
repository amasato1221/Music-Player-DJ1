# Music-Player-DJ1

音楽編集ソフト P1（[Music-Software-P1](https://github.com/amasato1221/Music-Software-P1)）と連携できる DJ ソフト「DJ1」です。Windows と Mac で動きます。

## 使い方
- 説明書（PDF）: アプリの「ヘルプ → 説明書（PDF）」、またはリリースのページの `DJ1-Manual-Windows.pdf`・`DJ1-Manual-Mac.pdf`（原稿は [docs/説明書](docs/説明書)）
- [Mac 版インストール手順書（PDF）](docs/guides/DJ1_Mac版インストール手順書.pdf)（友人に配る用。元の HTML は [docs/guides/src](docs/guides/src)）

## 設計書
- [基本設計書](docs/01_基本設計書.md)
- [詳細設計書](docs/02_詳細設計書.md)
- [画面遷移図](docs/03_画面遷移図.md)
- [DFD（データフロー図）](docs/04_DFD.md)
- [モック画面](docs/mock/README.md)

## ビルドとテスト
P1 の部品を `external/p1` に git submodule で取り込んでいます。取得するときは submodule も一緒に取得してください。

```
git clone --recurse-submodules https://github.com/amasato1221/Music-Player-DJ1
dotnet build Dj1.slnx
dotnet test Dj1.slnx --settings coverlet.runsettings --collect:"XPlat Code Coverage"
dotnet run --project src/Dj1.App -f net10.0-windows   # Windows で起動（Mac は -f net10.0）
```

- 必要なもの: .NET 10 SDK
- テストの内容は [docs/tests](docs/tests) のテスト仕様書にあります。
