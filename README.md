# Pmemo

Windows向けの簡単な紙面作成ソフトです。A4用紙の上に写真と文章をブロックとして配置します。

## 開発環境
- Windows 10 / 11
- C# / .NET 10
- WPF

## ブランチ運用
- `main`: リリース用
- `TEST`: 開発・動作確認用

## 現在の実装（初期試作）
- A4縦・横の編集キャンバス
- 写真ブロック・文章ブロックの追加
- ブロックのドラッグ移動・サイズ変更
- 文章のダブルクリック編集
- 選択ブロック削除（Delete）
- プロジェクトのJSON保存・読み込み（写真データを含む）
- Undo / Redo（Ctrl+Z / Ctrl+Y）
- Windows上でのGitHub Actionsビルド

## 起動
Visual Studio 2026等で `src/Pmemo.App/Pmemo.App.csproj` を開いて実行してください。
.NET 10 SDKとWindowsデスクトップ開発環境が必要です。

## 今後の実装予定
図形とテキストの連動、自動レイアウト、写真の表示位置・トリミング調整、明るさ・コントラスト・ガンマ調整、印刷・PDF出力を順次追加します。

## 開発メモ
構成は `CLAUDE.md` を参照。`src/Pmemo.Core`（ロジック）と `src/Pmemo.App`（WPF画面）に分かれ、
`tests/Pmemo.Core.Tests` の単体テストが CI で実行されます。
