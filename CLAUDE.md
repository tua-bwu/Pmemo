# Pmemo 開発メモ（AI向け）

かんたん紙面作成ソフト。A4紙面に写真と文章のブロックを並べる WPF アプリ（.NET 10）。対象は高齢の利用者で、Shift/Alt/Ctrl の組み合わせ操作は使わない（ホイール拡大縮小＋ボタン）。

## 構成
- `src/Pmemo.Core` … WPF非依存の計算・文書編集。単体テスト対象。
  - `Models/` 保存形式（DocumentModel, BlockModel）
  - `Layout/PageLayout.cs` 重なり判定・配置・移動・サイズ変更
  - `Imaging/CropMath.cs` トリミング計算（枠と画像位置・拡大率 ⇔ 画素範囲）
  - `Editing/DocumentEditor.cs` 文書の変更と元に戻す/やり直し
  - `History/UndoManager.cs`
- `src/Pmemo.App` … WPF画面。
  - `MainWindow*.cs` 入口 / Blocks=表示と選択 / Drag=移動・サイズ変更 / Editing=編集ダイアログ / File=保存・読込
  - `TextEditorWindow` 文章編集、`ImageCropWindow` トリミング編集
  - `Text/`, `Imaging/` 画面側の補助
- `tests/Pmemo.Core.Tests` … xUnit。

## ルール
- 保存形式（JSONのプロパティ名・enum名）を変えない。古いファイルが読めること（SaveFormatTests）。
- 文書の変更は必ず DocumentEditor 経由（履歴のため）。画面側は描き直しのみ。
- 計算ロジックは Core に置き、テストを足す。
- ローカルに dotnet が無い場合は GitHub Actions（テスト＋ビルド）で確認する。

## 変更箇所の目安
- 配置・重なりの挙動 → PageLayout
- 写真のトリミング挙動 → CropMath と ImageCropWindow
- ボタン・見た目 → MainWindow.xaml / App.xaml のスタイル
