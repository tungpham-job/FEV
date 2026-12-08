# PROJECT_CONTEXT_SYNC.md — GDriveSync / GDriveUploader

## 概要

**目的**: Furukawa Denki (FEV システム) のベトナム↔日本間ファイル共有  
**方式**: Excel VBA (VN側) が完了フォルダを ZIP 圧縮して Google Drive にアップロード → 日本側 PowerShell スクリプトが自動検出・ダウンロード・解凍・データサーバーへ同期

---

## 1. システム構成

### ファイル一覧

| ファイル | 役割 | 場所 |
|---|---|---|
| `Mod_CloudSync.txt` | VBA モジュール（VN 側） | Project file |
| `GDriveSync.ps1` | PowerShell スクリプト（JP 側） | Project file |
| `DATA_SYNC.ini` | JP 側設定ファイル | Project file |
| `Gdrive_uploader_flow_v4.svg` | フロー図（承認済み ✅） | Project file |

### フロー概要（flow v4）

3 レーン構成:

```
[VN / Excel VBA]          [Google Drive]          [JP]
                                              ┌─ メール受信 → クリック → DL（手動）
ボタン → フォルダ選択                           │
→ ZIP 圧縮                                    │
→ GetToken                                    │
→ ZIP アップロード  ───→ ZIP を受信            │
→ 公開権限設定     ←───  リンク生成            │
→ Flag アップロード ───→ Flag を受信  ─────────┤
→ リンクをメール貼付 ──────────────────────────┘
→ メール送信                    │
                               ↓ flag 検出
                        [GDriveSync.ps1 自動 8h/15h/20h]
                         ① DATA_SYNC.ini を UNC から更新
                         ② 前回DELETE失敗Flagをリトライ
                         ③ flag 確認・ZIP 検索・ダウンロード（サイズ検証付き）
                         ④ 重複 ZIP 削除
                         ⑤ ZIP 解凍・リスト記録
                         ⑥ 処理済み flag 削除（Drive DELETE）
                         ⑦ 確認済み発注番号のクリーンアップ
                            （ConfirmedDir に .csv があれば Drive/Local/Extract/List を削除）
                         → RealSync.exe 実行（未実装）
                           （new\ → UNC データサーバー同期）
```

---

## 2. 設定ファイル — DATA_SYNC.ini

```ini
[GoogleDrive]
ClientId       = YOUR_CLIENT_ID
ClientSecret   = YOUR_CLIENT_SECRET
FolderId       = YOUR_FOLDER_ID
RefreshToken   = YOUR_REFRESH_TOKEN
; FlagFolderId は不要 — GDriveSync.ps1 が Drive API で自動取得

[LocalPath]
DownloadDir    = C:\tool\task\Sync_CompletedData\GoogleDrive
ExtractRoot    = C:\tool\task\Sync_CompletedData\new
ListDir        = C:\tool\task\Sync_CompletedData\list

[UNCPath]
LogDir         = \\10.1.2.9\kyouyuu\F50.ベトナム設計センター\_完了データ同期\Log
IniDir         = \\10.1.2.9\kyouyuu\F50.ベトナム設計センター\_完了データ同期
ConfirmedDir   = \\10.1.2.9\kyouyuu\F50.ベトナム設計センター\_発注ツール\FEV\41_完了_確認済

[Settings]
TimeoutCheck   = 2000   ; UNCパス接続確認タイムアウト（ms）
```

> `IniDir`: VN側が `ExportIniToUNC` で `DATA_SYNC.ini` を書き出す先。JP側が起動時にここからコピーして反映する。  
> `ConfirmedDir`: 確認済み発注番号の CSV が置かれるフォルダ。STEP7 のクリーンアップ判定に使用。  
> `ZipTTLDays` は廃止 → STEP7 の ConfirmedDir ベース削除に置き換え済み。

---

## 3. VN 側 — Mod_CloudSync.txt（現状）

### Public マクロ
| マクロ | 用途 |
|---|---|
| `UploadFolderToDrive` | メイン処理（ZIP 化 → アップロード → Flag → メール） |
| `SetupSheets` | CONFIG / LOG シート初期化 |
| `ResetAuth` | OAuth トークン削除（再認証用） |
| `ClearLog` | SD シートのログをクリア |
| `ExportIniToUNC` | SYシートの認証情報を DATA_SYNC.ini に書き出し（UNC IniDir） |

### 主要関数と役割
| 関数 | 役割 |
|---|---|
| `BrowseForFolder` | `Application.FileDialog` でフォルダ選択 |
| `ZipFolder` | PS1 スクリプト生成 → Shell 実行 → `.done` ファイルでポーリング待機 |
| `GetValidAccessToken` | トークン有効期限確認 → 期限切れなら `RefreshAccessToken` |
| `RefreshAccessToken` | refresh_token で access_token 更新。`invalid_grant` 検出時は `[TOKEN_EXPIRED]` をログに記録 + MsgBox 通知 → `RunAuthorizationFlow` へ |
| `RunAuthorizationFlow` | 初回 OAuth2 認証フロー（ブラウザ起動 → コード入力）。再認証成功後に `ExportIniToUNC` を自動呼び出し |
| `UploadFileToDrive` | multipart/related で ZIP を Drive にアップロード |
| `MakePublicAndGetLink` | `permissions.create` → ダウンロードリンク生成。失敗時は `lbStatus` 更新 + `GoTo ErrHandle` |
| `GetOrCreateFlagFolder` | Drive 上の `Flag/` サブフォルダを取得または作成 |
| `UploadFlagToDrive` | Flag ファイル（.txt）を Drive にアップロード。最大2回リトライ |
| `ExportSyncLogToTxt` | SD シートの内容を .txt ファイルに出力（FEV同期ログフォルダ） |
| `ExportIniToUNC` | `WritePrivateProfileString` API で UNC 上の `DATA_SYNC.ini` の `[GoogleDrive]` 4項目を更新 |
| `LogMsg` / `ClearLog` | SD シートへのログ記録・クリア |

### UploadFolderToDrive の処理フロー
```
ClearLog
→ フォルダ存在チェック
→ ZipFolder（ZIP 圧縮）            失敗 → lbStatus 更新 + MsgBox + ErrHandle
→ GetValidAccessToken               失敗 → lbStatus 更新 + ErrHandle
→ UploadFileToDrive（ZIP アップロード） 失敗 → lbStatus 更新 + MsgBox + ErrHandle
→ MakePublicAndGetLink（公開リンク取得） 失敗 → lbStatus 更新 + ErrHandle
→ GetOrCreateFlagFolder             失敗 → lbStatus 更新 + LogMsg
→ UploadFlagToDrive（Flag アップロード・2回リトライ） 失敗 → lbStatus 更新 + LogMsg
→ ExportSyncLogToTxt（ログ出力）
→ 完了 MsgBox
```

---

## 4. JP 側 — GDriveSync.ps1（現状）

### 関数一覧
| 関数 | 役割 |
|---|---|
| `Read-IniFile` | DATA_SYNC.ini を読み込み hashtable を返す。`-Encoding Default`（ANSI/CP932）で読む |
| `Test-UncPath` | Runspace + `[System.IO.Directory]::Exists()` で UNC 到達確認（`$TimeoutCheck` ms タイムアウト） |
| `Init-Log` | LogDir 到達確認 → LogFile パス決定。到達不可時は DownloadDir にフォールバック |
| `Write-Log` | `[timestamp][LEVEL] msg` 形式でログ書き出し |
| `Get-AccessToken` | OAuth2 refresh_token → access_token。`invalid_grant` 検出時は `[TOKEN_EXPIRED]` をログに明記 |
| `Get-FlagFolderId` | Drive API で `Flag/` サブフォルダ ID を自動取得。JP側は作成しない |
| `Get-DriveFiles` | `files.list` でフォルダ内のファイル一覧取得 |
| `Get-DriveFileSize` | `files.get?fields=size` でファイルサイズ取得。`[long]` キャスト必須 |
| `Download-DriveFile` | `GET ?alt=media` でファイルをローカルに保存 |
| `Remove-DriveFile` | Drive API DELETE でファイル削除 |
| `Read-PendingState` | `pending_state.json` を読み込み hashtable を返す。不在時は `@{}` |
| `Write-PendingState` | `pending_state.json` に hashtable を書き出す |
| `Get-YearFromZipName` | `FEV-{yyyy}-*` から年を抽出 |
| `Get-ZipBaseName` | `_yyyymmdd_HHmmss` サフィックスを除去 |
| `Step-SyncIniFromUNC` | UNC IniDir から DATA_SYNC.ini をコピーしてスクリプト変数を再反映 |
| `Step-RetryPendingDeletes` | 起動時: `pending_state.json` の `pending_delete` を再試行 |
| `Step-DownloadZips` | Flag確認 → 新バージョン確認 → ZIP検索 → ダウンロード → サイズ検証。未発見カウンター管理 |
| `Step-DeduplicateZips` | 同名 ZIP の重複削除（最新タイムスタンプのみ保持） |
| `Step-ExtractZips` | ZIP 解凍 → `new\{year}年\` + `ListDir` にファイル一覧記録。エラー時 ZIP+リスト+フォルダ削除 |
| `Step-DeleteProcessedFlags` | リスト存在確認 → Drive 上の Flag を DELETE。失敗時は `pending_state.json` に記録 |
| `Step-CleanupOldZips` | ConfirmedDir に `.csv` が存在する発注番号のデータを Drive/Local/Extract/List から全削除 |
| `Invoke-RealSync` | **未実装** — RealSync.exe 呼び出し・exit code 確認 |

### MAIN フロー
```powershell
Read-IniFile (local)
Step-SyncIniFromUNC    # UNC から DATA_SYNC.ini をコピーして認証情報を再反映（失敗時はローカル継続）
Init-Log
Get-AccessToken              失敗 → exit 1
Get-FlagFolderId             未発見 → exit 0（VN側アップロード待ち）
Step-RetryPendingDeletes     前回DELETE失敗分を再試行                         # STEP2
Step-DownloadZips            [Case5][Case6] カウンター・サイズ検証・新版スキップ  # STEP3
Step-DeduplicateZips                                                          # STEP4
Step-ExtractZips             [Case7] エラー時 ZIP+リスト+フォルダ削除           # STEP5
Step-DeleteProcessedFlags    [Case9] 失敗時 pending_state.json に記録          # STEP6
Step-CleanupOldZips          ConfirmedDir CSV ベースで確認済みデータを全削除     # STEP7
→ Invoke-RealSync            ← 未実装
```

> Task Scheduler で **8:00 / 15:00 / 20:00** の 3 回/日に自動実行。

### pending_state.json 構造
```json
{
  "flag_not_found": {
    "FEV-2026-DSN-0208_20260922_164122.txt": 2
  },
  "pending_delete": [
    { "FlagId": "xxxxx", "FlagName": "FEV-2026-DSN-0208_20260922_164122.txt" }
  ]
}
```

---

## 5. 既知の問題と対処方針

| # | 問題 | 側 | 優先度 | 対処方針 | 状態 |
|---|---|---|---|---|---|
| 1 | ZIP アップロード失敗 | VN | 高 | lbStatus 更新 + MsgBox。手動リトライ | ✅ 対応済 |
| 2 | 公開リンク取得失敗 → メールにリンクなし | VN | 高 | lbStatus 更新 + GoTo ErrHandle で即停止 | ✅ 対応済 |
| 3 | Flag アップロード失敗 | VN | 中 | 2 回リトライ → lbStatus 更新 + LogMsg | ✅ 対応済 |
| 4 | 大容量ファイルでアップロードタイムアウト | VN | 中 | lbStatus にファイルサイズ表示 | ✅ 対応済 |
| 5 | Flag は残っているが ZIP が削除済み → ループ | JP | 高 | pending_state.json でカウンター管理、3 回で Flag を自動削除 | ✅ 対応済 |
| 6 | ZIP が途中でダウンロード失敗 → 以降スキップ | JP | 高 | ダウンロード後に Drive API でサイズ比較 → 不一致なら削除して再 DL | ✅ 対応済 |
| 7 | ZIP 解凍エラー（破損 / ディスク不足） | JP | 高 | catch → ZIP + リスト + 解凍フォルダを削除 → 次回再試行 | ✅ 対応済 |
| 8 | 複数 Flag 同時 → 処理時間が interval を超過 | JP | 低 | 順次処理を許容 | ✅ 許容 |
| 9 | Drive 上 Flag の DELETE 失敗 | JP | 中 | pending_state.json に記録、次回起動時にリトライ | ✅ 対応済 |
| 10 | 古い ZIP の TTL 削除失敗 | JP | 低 | ConfirmedDir CSV ベース削除に置き換え済み | ✅ 対応済 |
| 11 | RealSync.exe がエラーでも検知できない | JP | 中 | exit code を取得してログに記録、0 以外は WARNING | ⏳ 未実装 |
| 12 | refresh_token 期限切れ → sync 全停止 | JP+VN | 高 | VN: `[TOKEN_EXPIRED]` ログ + MsgBox + `ExportIniToUNC` で自動反映。JP: `[TOKEN_EXPIRED]` ログ明記 | ✅ 対応済 |

---

## 6. 残タスク (S49)

### 未実装 — 実装前に確認情報が必要

#### Case 11 / `Invoke-RealSync`
- 対象ファイル: `GDriveSync.ps1`（関数名は宣言済み、本体未記述）
- 内容: STEP⑦完了後に `RealSync.exe` を呼び出し、`new\` → UNC データサーバーへ同期
- exit code を取得してログ記録。0 以外 → WARN ログ
- **実装前に必要な情報:**
  1. `RealSync.exe` の配置パス（JP マシン上）
  2. コマンドライン引数の形式（source / dest 指定方法）
  3. 同期先 UNC パス（`new\` → どこ）
  4. `DATA_SYNC.ini` に `[RealSync]` セクションを追加するか、パスをハードコードするか

#### Task Scheduler セットアップスクリプト
- 対象ファイル: `Setup-TaskScheduler.ps1`（未作成）
- 内容: `GDriveSync.ps1` を 8:00 / 15:00 / 20:00 の 3 トリガーで自動登録
- **実装前に必要な情報:**
  1. 実行アカウント（SYSTEM / NetworkService / 特定ユーザー）
  2. ユーザー未ログイン時も実行するか
  3. 土日祝も実行するか
  4. タスク名（例: `"FEV_GDriveSync"`）

### Step-DownloadZips — 新バージョンスキップロジック（実装済み）
同一発注番号の新しいリストが ListDir に存在する場合（タイムスタンプ比較）:
- 古いフラグを Drive から DELETE してスキップ → 重複処理防止

### Step-ExtractZips — 起動時クリーンアップ（実装済み）
ExtractRoot 内の発注番号フォルダを走査して ListDir にリストがないものを削除:
- 前回解凍エラー / ZIP 先削除後に残った中途半端なフォルダを対処

### デプロイ手順（テスト前チェックリスト）
1. `GDriveSync.ps1` と `DATA_SYNC.ini` を同一フォルダに配置
2. `DATA_SYNC.ini` に `ClientId` / `ClientSecret` / `FolderId` / `RefreshToken` を記入
3. VN 側 Excel で初回アップロードを実行 → `Flag/` サブフォルダが Drive 上に作成される
4. JP 側で `GDriveSync.ps1` を手動実行してログを確認
5. Task Scheduler に 3 トリガーを登録
