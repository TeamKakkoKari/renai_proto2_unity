# 引き継ぎドキュメント（プロジェクト共有用）

このプロジェクトは、オーナーとAIアシスタント「むぎ」（Muse）の会話を通じて開発してきました。Museの会話自体は他のアカウントと共有できないため、プロジェクトの文脈・設計方針・決定事項・現在の状態をこのドキュメントに集約します。

協力者は、まずこのドキュメントと `README_開き方.md` を読めば全体像がつかめます。自分のAIアシスタントにこのドキュメントを読ませれば、会話の文脈を引き継ぐこともできます。

- 最終更新: 2026-12-04
- 現在のバージョン: **v55**

## プロジェクト概要

- ことばを紡ぐ恋愛シミュレーション「プロトタイプ2」の **Unity版**
- 原作はGodot版（別リポジトリ `TeamKakkoKari/renai_proto2`、v9まで開発）。Unity版はその移植として始まり、現在はUnity版が主な開発ライン
- 遊び方：5つの地域（ステージ）で、提示された単語を自由に組み合わせて文章を作り、キャラクターと会話する。文章の評価によって好感度・面白さ・信頼度が変動し、好感度20以上で特別な質問が解放される

## キャラクターとステージ

| 種族 | 名前 | ステージ |
|---|---|---|
| エルフ | リーリア | 森の遺跡（forest） |
| ドワーフ | グリム | 鉱山（mine） |
| 獣人 | レオ | サバンナ（savanna） |
| 人間 | ユイ | 街（city） |
| 小人 | ピピ | 神秘の森（mystic_forest） |

## 設計方針（重要：この考え方は変えないでください）

- 目指す体験は、プレイヤーに「より実際の人と会話をしている意識」を与えること
- **文法の正しさだけで好感度や面白さを決めない。** 評価の軸はそれぞれ独立させる：文法の自然さ／理解度／意図／文脈適合／キャラクター相性／面白さ／好感度／信頼度／不快度
- 文の理解度と好感度・面白さを直接結びつけない
- 曖昧な文は許容し、キャラクターが聞き返したり、独自に解釈したりする
- 一方で、話題の逸脱や、敬体・文体だけの一言返事のような「会話になっていない発言」は厳しくチェックする（実在の人との会話らしくするため）
- 文法の正確さより、会話としての楽しさ・自然さ・意外性を重視する

## UIの厳守事項（オーナー指示：すべてのUI作業に適用）

1. **文字の重なり防止**：文字同士、文字とボタン/アイコン/画像を重ねない。文字数が増えても衝突しない設計にする
2. **レイアウトの統一**：余白・行間・文字サイズ・位置を統一し、不要な絶対配置を避ける
3. **はみ出し対策**：長文は適切に折り返し、意図しない横スクロールを出さない。重要な文章を勝手に切り捨てない
4. **画面サイズ対応**：ウィンドウサイズが変わっても崩れない（割合・最大幅・最小幅、アンカーを活用）
5. **完成後の表示検証（必須）**：①文字の重なり ②ボタン/画像へのはみ出し ③表の列からのはみ出し ④長文の折り返し ⑤間隔・位置の統一 ⑥ウィンドウサイズ変更時の崩れ ⑦スクロールの動作、を確認し、問題は原因を特定して直す
6. **方針**：見た目だけで問題を隠さず根本原因を直す。既存の機能やデザインを不必要に変えない

UIを変更したら、push前にモック画像などで重なり・はみ出しを検証するのがこのプロジェクトの進め方です。

## 技術構成

- **Unity 2022.3.47f1**（共同編集ではバージョンを揃えること。違うバージョンで開くと変換が入り、差分が汚れます）
- UIは `Assets/Scripts/MainGame.cs` がコードで構築しますが、v22からはエディタメニュー「RenaiProto2 > UIをシーンに生成」でUI一式をシーンのヒエラルキーに実体化でき、手動編集（位置・大きさ・色・文字）がそのまま反映されます（実行時は名前で再利用し、レイアウトは上書きしない仕組み）。シーンにUIが無ければ従来通りコード生成のみで動作します。オブジェクトの名前と親子関係が再利用の鍵なので、編集時は変えないこと。ただし v23 から、吹き出し（SpeechBubble / NameLabel / PersonalityLabel / DialogueLabel / NextButton）と発言プレビュー（SentenceLabel / SpeakButton）は実行時に文字量でレイアウトを自動調整するため、シーンで手動編集したこれらの位置・大きさ・フォントサイズは再生時に上書きされます。v25 から、ボタン・ピル・上部帯は角半径10pxの ButtonSprite を使い、Button の遷移は None（色は Image の色で直接決める）。v26 から ButtonSprite には2pxの灰色の枠線が入る（白いボタンがクリーム色のパネル上で見えるようにするため）。RoundedSprite（角半径26px・ボーダー26px）は高さ80px以上のパネル専用で、小さい部品に使うと Sliced 描画が潰れて背景が消えるため使わないこと。v43 からは配置・文字サイズ・フォントの「正」は UiSettings（上記参照）が持ち、部品ごとのロックが ON の部品だけシーン側の値が優先される
  - UI要素を作る親オブジェクトには必ず RectTransform の位置・サイズを設定すること（v19で、これを忘れたために上部バーがずれる不具合が起きました）
  - レイアウトは1280×720を設計基準に、端・中央へのアンカー方式で配置しています（v19で統一）
- 評価ロジック：`Evaluator.cs`／文章解析：`SentenceAnalyzer.cs`（助詞・接続語を利用した日本語文章解析、v10で追加）
- **データ駆動**：`Assets/Resources/data/` のJSON（characters / stages / words / scores / stories）を編集すれば、コード不要でキャラクター・単語・評価値・物語を追加できます
- 日本語フォント：M PLUS Rounded 1c Bold を同梱（`Assets/Resources/fonts/`）

## バージョン履歴（要約）

詳細は `README_開き方.md` の各バージョンの節を見てください。

- v10：文章解析システム（助詞・接続語）を追加
- v11：単語選択UIをカテゴリー別タブ＋グリッドのパレットに改修
- v12：好感度の引き継ぎ対策とテキスト表示の対策
- v13：発言エリアの独立、面白さステータス、お気に入り単語
- v14：参考画像に合わせた画面構成の組み替え、森の背景とリーリア立ち絵を新規生成、信頼度ステータスと単語検索を追加
- v15：フォントを太字に変更し文字サイズを拡大、縁取りで視認性向上
- v16：UI厳守事項に沿ったはみ出し対策
- v17：「すべて」タブの行重なりをページ送りで解消
- v18：エルフ・獣人・人間の立ち絵と表情差分を提供イラストに置き換え
- v19：上部ステータス表示のずれ（親のRectTransform未設定が原因）を修正し、全要素のアンカー方式を統一
- v20：単語選択フェーズのUI/UX改善（単語ボタンの大型化・均一化、選択状態のパレット連動、タブの選択中スタイル）
- v21：ドワーフの立ち絵と表情差分を提供イラストに置き換え
- v22：UIをシーンのヒエラルキーに生成して手動編集できるようにした（エディタツール `Assets/Editor/UiSceneBuilder.cs` を追加）
- v23：吹き出しの文字が枠外にはみ出す問題を、BestFitを使わない自動フィット（文字量に応じたフォントサイズ＋吹き出し高さの自動調整）で修正。吹き出し・発言プレビューだけは実行時にレイアウトを上書きする
- v24：リーリアとユイに瞬きアニメーションを追加（提供GIFからフレームを透過化し、`characters.json` の `blink` に登録。対応表情の表示中に不定期に瞬きする）
- v25：ボタン・上部バー・タイマーの読みやすさを全体修正。角丸スプライトのボーダー26pxが小さいボタンで潰れて背景が1pxの線になっていた問題を、角半径10pxの ButtonSprite で修正。Button の ColorTint（白）がボタンの紺色を上書きしていた問題を、遷移を None にして修正。吹き出しを388pxに広げ、人名の行またぎ防止と名前の描画順固定を追加。タイマーは濃い帯の上にまとめた
- v25：ボタン・上部バー・タイマーの読みやすさを全体修正。角丸スプライトのボーダー26pxが小さいボタンで潰れて背景が1pxの線になっていた問題を、角半径10pxの ButtonSprite で修正。Button の ColorTint（白）がボタンの紺色を上書きしていた問題を、遷移を None にして修正。吹き出しを388pxに広げ、人名の行またぎ防止と名前の描画順固定を追加。タイマーは濃い帯の上にまとめた
- v26：吹き出しの文字を枠内に収める・単語ボタンを白背景＋黒文字に。LayoutBubble で名前・性格・セリフ・次へボタンを吹き出し本体の子にして吹き出し内座標で配置（シーンの位置ずれに左右されない）。タイプライター自然終了時も FinishTyping で再レイアウト。単語ボタン・タブ・チップ・小ボタンは白背景＋黒文字（選択中は淡い緑）、ButtonSprite に2pxの灰色の枠線を追加。発言ボタンは緑・発言パネルは紺のまま
- v27：全データの中身を監査し、文字のはみ出し・切れを全体修正。セリフ最大5行。LayoutBubble は SetRectForce（preserveLayout を無視して直接設定）を使い、Update() で配置ずれを検出したら直す安全網を追加。評価カードの結果表示は先頭3件まで。選べる単語は12個まで（MaxSelectedWords）。監査結果：最長質問31文字・最長エンディング57文字・最長単語6文字。版数ラベルはシーン再利用時に MkLabel がテキストを設定しないため v22 のまま残る問題があり、実行時に直接テキストを書き込むよう修正（これで版数表示が実行中の版数を正しく示す）
- v28：セリフ・性格文の改行をコード側で入れる（WrapText）。Text の折り返し設定に依存しないため、シーンの Text がどんな設定でも必ず複数行になる。タイプライターとも両立（改行も正しいタイミングで現れる）。人名の行またぎ割れと行頭禁則（。 、 」 ））も避ける。全175件のセリフを検証済み
- v29：文字の Height を大きくし、文の途切れを直す。行高見積もり 1.32→1.50倍＋余白（性格12px・セリフ16px・吹き出し下20px）、名前の箱28→40px。縦の切れ方を Truncate→Overflow に変え、シーンの Truncate も実行時に上書きするので、高さが多少ずれても文字は切れない。吹き出し高さ上限340px（パレット上端448より上）を超えそうな長いセリフだけフォントを小さくする。検証：全セリフで最長吹き出し307px・下端399px、報告の「森の花が咲きました。どう思いますか？」は22px・2行・吹き出し261px
- v30：リーリアの全身立ち絵（通常表示）に瞬きアニメーションを追加。ユーザー提供の全身瞬きGIF（6フレーム）を背景透過化し `lilia_default_b0〜b5.png` として `blink` の `default` に登録。コード変更なし（`SetExpression("default")` が既に `SetupBlink` を呼ぶため）。メイン画面（物語・単語選択中）でも全身のまま瞬きする。ユイは従来通り neutral のみ
- v31：エルフルートβを実装。フェーズ制ルート（出会い→交流イベント→告白→結婚）、条件付きbeat（if/フラグ/背景切替）、告白ゲート（好感度50・信頼度8・評価great/good）、結婚（80以上で特別版）/友情エンディング＋リザルト画面。設計は ELF_ROUTE_設計.md。他4キャラは従来形式のまま
- v32：好感度が下限（-20）に達していたら章末判定で別れエンディング（攻略失敗）になるよう変更（無限ループ対策）。第2章の繰り返し時はヒントを画面表示
- v33：好感度マイナス時に質問が出なくなる不具合を修正。原因は QuestionByIndex が min_affection 未指定の質問にも既定値0を適用していたこと。明記された質問（特別質問・好感度20以上）だけを制限するよう変更
- v34：正しい文がマイナス判定される評価バグを修正（「な」の分類を語尾→接続に変更／文末の語尾列は1つとして数え、好みの語尾は連結判定）。検証用ハーネス ~/workspace/dev_checks/evalharness/ で実データ評価を確認。あわせてマイナスのまま章末を2回迎えたら別れ→リザルトになるよう変更
- v35：一言返事の反応を振り分け。Yes/Noで答えられる質問（characters.json の short_ok、全18問）への肯定は新反応 brief（穏やかな受け止め・joy表情）。答えになっていない一言は minimal のまま、表情を sad→neutral に弱めセリフも戸惑い寄りに差し替え。設計方針：数値と演出を一致させ、落胆は失言と「答えになっていない」場合だけに残す
- v36：単語入力に「おすすめ」タブ（質問の話題の内容語最大8＋基本語13＋好きな話題、24語以内・質問開始時の既定タブ）と「打って変換」（検索欄で Enter／変換ボタン→ WordSegmenter の最長一致で単語チップ化、未変換分は入力欄に残す）を追加。案2（回転ずし）は将来の別モード候補として保留
- v37：語彙を109→176語に拡充し、全単語に reading（読み仮名）を追加。WordSegmenter と検索が読み仮名でも引ける（ひらがな入力のまま変換可能）。変換できなかった言葉は評価カードに表示する
- v39：エルフルートの背景4場面にユーザー提供の画像を入れ、stages.json の bg_forest_deep／bg_festival／bg_hill_sunset／bg_shrine を登録。森の奥（薬草集め）・星祭りの夜・夕景の丘（告白）・森の祠（結婚）で背景が切り替わる。元画像は約500×500・6フレームのGIFアニメで、静止画として1フレーム目を16:9に切り抜き1920×1080のPNG化したもの。残り6枠（bg_village／bg_lake／bg_ruins／bg_forest_morning／bg_festival_day／bg_shrine_in）はまだ空
- v49：UI調整ウィンドウに「予想プレビュー」を追加（ユーザー要望「変更が反映されたか再生しなくても分かるよう、変更後の予想画像を出してほしい」への対応）。フッターとレイアウト検証の間に配置し、作業コピーの現在値だけから会話画面の予想図を EditorGUI.DrawRect＋GUI.Label で描く（シーンの有無・再生状態に依存せず、シーン実値は読まない）。座標は UiLayoutValidator と同じ設計座標系（基準解像度を左上原点とし、ウィンドウ幅に合わせて一律縮小）で、部品矩形の原点・寸法が検証側の式と一致することを代表値で手計算と突き合わせ済み。描画部品：背景、上部バー（帯＋ピル2つ：588/836,8 起点は検証と同じ）、立ち絵枠、吹き出し（名前「リーリア」＋評価見出し・セリフのサンプル文を bubblePadding/bubbleTopPadding/dialogueFontSize 込みで内側に描画。高さは MainGame.LayoutBubble と同じ組み立てでサンプル文の行数から見積もり、340px上限のフォント縮小も再現）、発言パネル（チップ欄はパネル+16,+38、検証の絶対座標 816,130 と等価）、パレット（検索バー・検索ボタン2つ・タブ欄・単語グリッドのセル。セル計算は検証と同じ cellW=gridWidth/cols、cellH=min(44, gridHeight/rows)）、評価カード。ロック中の部品はグレー＋収まれば「（ロック中）」表記、凡例1行と「設定値から描いた予想図です。ゲームへの反映は再生開始時です。」の注意書きつき。ラベルは推定文字幅が枠を超える場合は描かない（厳守事項のはみ出し防止）。編集中は OnWorkingChanged→Repaint で即時追従。あわせて Iruja の UiSettings.asset 変更（bubblePadding/bubbleTopPadding 30化、askPanelY 100、askPanelHeight 400、paletteHeight 1000）を validcheck のアセット検証モード（引数に .asset パスを渡すと実値で検証するモードを新設）で精査し、引っかかった3項目だけ初期値へ戻した：paletteHeight 1000→256（画面はみ出し）、askPanelHeight 400→340（発言パネルがパレット・評価カードと重なる。単体切り分けで両重なりの原因と特定）、bubblePadding 30→16（吹き出し高さ上限超過の原因。bubbleTopPadding は単独では通る）。検証を通った bubbleTopPadding 30・askPanelY 100 は保持。Main.unity には不干渉。幾何検証スクリプトの asset==cs チェックには、この2項目を ASSET_OVERRIDES として明記（他のフィールドの不一致は従来通り FAIL）。検証：スタブ両ビルド 0 エラー（スタブ追加は EditorGUI.DrawRect／GUI.Label／GUIStyle の実在メンバ／EditorGUILayout.GetControlRect／EditorWindow.position のみ）、validcheck 自己テスト ALL PASSED＋現行アセット検証 0 件、evalharness 既知ケース（Q8 好感度50 で +14 great）・simcheck・datacheck・testplaycheck（版数アサーションを v49 に更新）・幾何検証すべて PASS、データファイル無変更。Unity エディタでの実確認は未済（予想図が表示されること・値を変えると追従すること）
- v50：UI調整ウィンドウのレイアウト不具合を修正（v49 の実機確認でユーザー報告）。不具合：①項目編集欄のスクロール領域が数十pxに潰れてフィールドが見えず・スクロールもできず編集不可、②予想プレビューの右端がウィンドウからはみ出して見切れる。真因：①予想プレビュー（高さ＝基準解像度720×縮小率で数百px）と検証エリアを、項目編集専用の BeginScrollView の下に非スクロールで積んでいたため、ウィンドウ高さの中で編集欄のスクロールビューが最小化された。②プレビューの縮小率を position.width（ウィンドウ全体幅）から計算しており、実際に割り当てられたレイアウト幅より描画幅が広かった。修正：OnGUI を組み直し、ツールバー以下（DrawPart・DrawFooter・DrawExpectedPreview・DrawValidation）を1つの外側 BeginScrollView に入れ、項目編集専用の内側スクロールビューを廃止。プレビューは EditorGUILayout.GetControlRect(false, 0f) で実際に割り当てられる幅を先に測り、scale = min(割当幅/基準幅, 340/基準高)（PreviewMaxHeight=340）とし、area.width = 基準幅×scale にして左寄せ（右端は必ず area 内）。再生中でも項目編集が可能な点は従来通り。机上確認：1200×700 では scale=0.472（高さ上限が決定）、プレビュー 604×340 が割当幅 約1160 に収まる。800×500 でも同じく scale=0.472 で 604 幅が割当幅 約760 に収まる。どちらのサイズでも編集欄はスクロールビューの先頭に自然な高さで並び、潰れない。変更は UiSettingsWindow.cs と MainGame.cs（版数表示のみ）。UiSettings.asset・データファイル無変更。検証：スタブ両ビルド 0 エラー（新規API追加なし）、evalharness 既知ケース（Q8 好感度50 で +14 great）・simcheck・datacheck・testplaycheck（版数アサーションを v50 に更新）・validcheck すべて PASS。幾何検証は asset==cs bubbleX の1件のみ FAIL だが、これは本修正とは無関係で、Iruja の 0e0bbb7（bubbleX 16→1000、2026-12-04 10:10 push）によるアセット側の先行変更が原因（アセットは今回のスコープ外として無変更）。Unity エディタでの実確認は未済（ウィンドウを小さくしてもスクロールで全項目を編集できること・プレビューの右端が見切れないこと）。
- v51：UI調整ツール本格化 第1段階（レイアウトエディター化 Phase 1）。UI調整ウィンドウをタブ式から3ペイン構成へ再設計：左ペイン（幅180）＝部品一覧の階層表示（会話画面＞立ち絵／吹き出し、その子として名前・セリフ＝選択時は吹き出しの項目、発言パネル、単語パレット、評価カード、上部バー、共通。ロック中は「（ロック中）」表示つきで選択可・編集不可は従来通り）、中央ペイン＝大きなプレビュー、右ペイン（幅316・内部スクロール）＝選択中部品のプロパティ（先頭に現在矩形の読み取り表示：設計座標。吹き出しの高さは「自動計算（サンプル文で約N）」、上部バーのX/Yは「0（固定）」・幅は「画面幅」、共通は「なし」。その下に従来の項目編集、最下部にレイアウト検証）、下部フッター＝未保存表示＋推奨値に戻す／編集を取り消す／設定を保存（従来通り）。最小サイズ 980×620。プレビュー高精細化（A案）：背景＝実物 bg_forest.png を ScaleAndCrop、立ち絵＝実物 lilia.png を実行時（SetPortraitTex）と同じ規則でアスペクト維持・中央配置、パネル類＝実物 Assets/UI/rounded_panel.png を色付けコピー（実行時の生成色で着色しキャッシュ、OnDisable で破棄）して GUI.DrawTextureWithTexCoords で9スライス描画（角は半径26px換算。なお角丸画像の実在場所は Resources/assets ではなく Assets/UI だった）、文字＝実フォント（working.baseFont、無ければ Resources の M PLUS Rounded）を使った GUIStyle。部品矩形・吹き出し高さ見積もりは UiLayoutValidator／従来プレビューと同一計算を解像度スケール（sx, sy, fs）へ一般化し、基準解像度では v49 の見積もりと一致。ドラッグ編集：部品クリックで選択（3ペイン連動、選択中は橙枠＋ハンドル）、本体ドラッグで移動、隅・辺ハンドルでリサイズ。反映先は部品が直接持つ項目のみ（吹き出し＝bubbleX/Y/Width ※高さは自動計算で対象外・上辺ドラッグは移動として扱う、立ち絵＝portraitX/Y/Width/Height、発言パネル＝askPanelX/Y/Width/Height、パレット＝paletteX/Y/Width/Height、評価カード＝evalCardX/Y/Width/Height、上部バー＝topBarHeight のみ）。最小幅20／最小高さ10で反対辺を保持。書き込みは作業コピーへ直接＋workingSO.Update＋OnWorkingChanged（変更数カウント・シーンプレビュー・再描画に合流）。Undo 対象外（Phase 2）。ドラッグ中はステータス行に設計座標の現在値を表示。解像度切替（参照解像度／1920×1080／960×540）はプレビュー確認専用で referenceWidth/Height は変更しない。部品矩形は検証と同じ解像度別再計算（X・幅は sx 倍、Y・高さは sy 倍、フォントは fs 倍）。ズームはフィット／50%／75%／100%、パンは右・中ドラッグ（空き地の左ドラッグでも可）＋ClampPan で最低80pxは画面内に残す。描画は GUI.BeginGroup でクリップし他ペインへはみ出さない。ロック中の部品はグレー表示でドラッグ不可。要素の追加・複製・削除・名前変更は対象外（固定部品モデル維持）。変更は UiSettingsWindow.cs と MainGame.cs（版数表示のみ）。UiSettings.asset・データファイル無変更、UiSettings の項目追加なし。検証：スタブ両ビルド 0 エラー（スタブ追加は実在APIのみ：GUI.DrawTexture／DrawTextureWithTexCoords／BeginGroup／EndGroup、Event／EventType、GUIUtility.hotControl／GetControlID、FocusType、ScaleMode、Texture2D.GetPixels／SetPixels、Rect.xMax／yMax／position／Contains、Vector2 の除算、Mathf.Round、GUIStyle.font／コピーコンストラクタ、GUILayout の Label／FlexibleSpace／MaxWidth 等、GUILayoutUtility.GetRect）、evalharness 既知ケース（Q8 好感度50 で +14 great）・simcheck・datacheck・testplaycheck（版数 v51 へ更新＋タブ前提の Toolbar アサーションを3ペイン構造のアサーションへ差し替え）・validcheck（自己テスト＋現行アセット 0 件）・幾何検証すべて PASS。ドラッグ換算の机上検証：基準解像度フィット（scale 0.6875）で +68.75px ドラッグ＝設計 +100、1920×1080 プレビュー（sx=1.5, scale 0.4583）でも同じ +68.75px＝設計 +100 となり解像度に依らず設計単位で一致。Unity エディタでの実確認は未済（3ペイン表示、ドラッグで値と予想図が連動すること、解像度切替、保存して再生すると反映されること）。今後の予定：Phase 2＝Undo/Redo・設定プロファイル保存/読込・変更前後比較、Phase 3＝PNG出力（プレビュー描画のテクスチャ化方式）・グリッド/吸着/整列・デザイン設定拡張（背景色・透明度など、UiSettings と MainGame の変更を伴う）
- v52：UI調整ツール本格化 第2段階（Phase 2）。変更は UiSettingsWindow.cs と MainGame.cs（版数表示のみ）と .gitignore。①Undo/Redo：作業コピーへの変更（数値フィールド＝DrawField の変更確定時、ドラッグ移動/リサイズ＝開始時に1回だけ、ロック切替、シーン取り込み CapturePart、推奨値に戻す ResetToDefaults、編集を取り消す ReloadWorking、プロファイル読み込み）の直前に Undo.RecordObject(working, ラベル) を記録。Undo.undoRedoPerformed に OnUndoRedoPerformed（workingSO.Update→OnWorkingChanged で変更数・シーンプレビュー・再描画を同期）を OnEnable で登録し OnDisable で解除。フッターに「元に戻す／やり直す」ボタン（Undo.PerformUndo/PerformRedo、履歴が無ければ無動作・常時有効）と Ctrl+Z/Ctrl+Y の案内を追加し、フッター予約高さを 92→118px に調整。保存（CopySerialized でアセットへ書く処理）自体は Undo 対象外。②設定プロファイル：左ペインの部品一覧スクロール内・下部に「プロファイル」節を新設（DrawProfileSection）。保存先は Assets/Settings/Profiles/<名前>.asset（Resources の外。MainGame の Resources.Load と無関係）。一覧は AssetDatabase.FindAssets("t:UiSettings") で列挙しキャッシュ（保存・削除で無効化）。保存は作業コピーを CopySerialized した別アセットを CreateAsset、同名は確認ダイアログのうえ既存アセットへ CopySerialized で上書き。読み込みは CopySerialized で作業コピーへ写すだけ（確定は「設定を保存」の2段階を維持、読み込みも Undo 可）。削除は確認ダイアログ付きで DeleteAsset。名前は SanitizeProfileName でファイル名不可文字と / \ を除去し、空なら保存不可（ダイアログで通知）。プロファイル置き場は .gitignore に Assets/Settings/ と Assets/Settings.meta を追加してリポジトリ対象外にした（フォルダはウィンドウが初回保存時に CreateFolder で自動作成）。③変更前後の比較：中央ペインのツール列に「比較」トグル（compareMode）を追加。ON の間、保存済み settings の部品矩形を灰色の破線枠（PvDashedFrame）でプレビューへ重ね描きし、ステータス行の下に凡例を表示（プレビュー領域の高さ見積もりも凡例ぶん調整）。矩形計算は ComputePvParts を (UiSettings, resW, resH) に引数化して作業コピーと保存済みで共用し、描画コードの二重化を避けた。検証：スタブ両ビルド 0 エラー・0 警告（editorcheck スタブ追加は実在APIのみ：Undo.RecordObject/undoRedoPerformed/PerformUndo/PerformRedo、AssetDatabase.CreateAsset/DeleteAsset/FindAssets/GUIDToAssetPath/IsValidFolder/CreateFolder）。新規 p2check（実物コードの SanitizeProfileName をリフレクションで実行：空・空白のみ・スラッシュ/バックスラッシュ除去・前後空白除去・日本語名保持など全ケース PASS＋ComputePvParts の引数化と Phase 2 メソッドの存在確認）・evalharness 既知ケース（Q8 好感度50 で +14 great）・simcheck・datacheck・testplaycheck（版数 v52 へ更新＋Phase 2 のコードアサーション追加）・validcheck（自己テスト＋現行アセット 0 件）・幾何検証すべて PASS。プロファイルの保存→読み込みの往復と Undo でドラッグ前の値に戻ることは、CopySerialized が v44 以来実機で実証済みの経路と同一であることから机上で確認（実機確認は未済：Ctrl+Z で戻ること、プロファイルの保存/読み込み/削除、比較トグルの破線枠表示）。今後の予定：Phase 3＝PNG出力（プレビュー描画のテクスチャ化方式）・グリッド/吸着/整列・デザイン設定拡張（背景色・透明度など、UiSettings と MainGame の変更を伴う）
- v53：UI調整ウィンドウのプレビュー不具合の修正（A案）と堅牢化。変更は UiSettingsWindow.cs と MainGame.cs（版数表示のみ）。不具合：v51 以降、プレビューに背景と立ち絵しか表示されずパネル類（上部バー・吹き出し・発言パネル・パレット・評価カード）が消え、GUIClip 不均衡エラー（"Pushing more GUIClips than you are popping"）も出ていた。真因：`Assets/UI/rounded_panel.png` は isReadable: 0（Read/Write 無効）なのに、プレビューの GetTintedPanel が色付けコピー作成に GetPixels() を呼び例外となり、DrawPreviewArea の GUI.BeginGroup（旧1010行）と EndGroup（旧1020行）の間で描画が止まっていた（コード上の Begin/End の対自体は揃っている）。修正：①GetTintedPanel と tintCache を廃止し、PvPanel は元テクスチャ panelTex を GUI.color の色指定で9スライス描画する方式へ変更（ゲーム側 Image の「白スプライト×色指定」と同じ原理。GUI.color は try/finally で必ず復元）。panelTex が null の場合は従来通り PvBox の単色＋枠線へフォールバック。②DrawPreviewArea の BeginGroup〜EndGroup を try/finally 化し、描画中の例外でも EndGroup の実行を保証。③左右ペインの BeginScrollView の内容も try/finally で囲み EndScrollView の実行を保証。④リフレクションアクセサ（GetFloat/GetInt/GetBool/SetFloat/SetInt）に FieldOf の null ガードを追加し、DrawLockRow の FindProperty 結果にも null ガードを追加。B案（素材の Read/Write 有効化）は不採用で、.meta を含む素材・UiSettings.asset・データは無変更。あわせてエディタファイル全体のエラー洗い出しを実施（一覧は本ドキュメントの「UI調整ウィンドウのエラー洗い出し一覧（v53）」節）。検証：スタブ両ビルド 0 エラー・0 警告（uicheck スタブに実在API GUI.color を追加。スタブの Texture2D.GetPixels 定義自体は実在APIのため残置したが、ウィンドウ側の呼び出しが消えたことは grep で確認済みで、残る言及は経緯を記したコメント内のみ）、evalharness 既知ケース（Q8 好感度50 で +14 great）・simcheck・datacheck・testplaycheck（版数 v53 へ更新＋v53 のコードアサーション追加：ピクセル操作の呼び出しなし／GUI.color 色指定／finally での EndGroup・EndScrollView 保証）・validcheck（自己テスト＋現行アセット 0 件）・p2check・幾何検証すべて PASS。Unity エディタでの実確認は未済（パネル類が全部表示されること、GUIClip エラーが出ないこと、パネルの色味がゲーム側と大きく違わないこと）。今後の予定：Phase 3＝PNG出力・グリッド/吸着/整列・デザイン設定拡張（従来通り）
- v54：吹き出し内の名前・セリフへの細かなテキスト設定（ユーザー承認済み）。UiSettings の吹き出しグループに8項目を追加：nameColorOverride（bool、初期値 false）／nameTextColor（Color、初期値＝textColor 既定値と同値 0.22,0.18,0.14,1）／nameOffsetX・nameOffsetY（float、初期値 0、Range -100〜100）、およびセリフ側の dialogueColorOverride／dialogueTextColor／dialogueOffsetX／dialogueOffsetY（同仕様）。色は上書きスイッチ方式：override ON かつ bubbleLocked でないときだけ専用色を使う。注意点として、名前の従来色は textColor ではなく「生成時・LayoutBubble では緑（0.25,0.45,0.25）、StartStage ではキャラクターの accent 由来の Lerp 色」で、表示上は LayoutBubble 側が最後に効く。OFF 時のピクセル同一性を守るため、MainGame には NameColor(fallback)／DialogueColor(fallback) ヘルパーを入れ、各適用箇所は従来の色式を fallback として渡す形にした（セリフ色は LayoutBubble で従来触られていなかったため、ON のときだけ代入する）。オフセットは LayoutBubble の SetRectForce 引数に加算するだけ（y の積み上げ・吹き出し高さ計算には影響させない。SetRectForce はロック時にスキップされるため、オフセットも自動的にロック対象になる）。UiSettingsWindow は吹き出し PartDef の fields と Labels へ項目を追加しただけで、編集・太字変更表示・未保存カウント（RecomputeChanged は全フィールド反射比較）・Undo（DrawField の RecordUndo）・プロファイル（CopySerialized）に自動で含まれる。プレビュー（DrawPvBubble）は名前・セリフのサンプルにオフセット（pvSx/pvSy 換算）と専用色（override 時）を反映。UiLayoutValidator には吹き出し内側チェックを2項目追加（ComputeBubbleHeight を out persH/dlgH 付きに変更し、オフセット適用後の名前・セリフ矩形が吹き出し枠内に収まるかを全解像度で判定。チェック総数は 70→72）。validcheck に自己テスト4件を追加（dialogueOffsetY=100／nameOffsetX=100／nameOffsetY=-100 で検出、±10以内は問題なし）。UiSettings.asset は新項目を含まないまま push し、Unity が初期値で補完する（幾何検証スクリプトは v54 新項目のアセット欠落を正常として扱い、初期値の中立性を別途チェック）。初期値（override OFF・オフセット 0）では実行時レイアウトが従来とピクセル単位で同一であることを、幾何検証（オフセット0時の名前矩形が v42 基準と一致）とコード構成で機械確認済み。同じ仕組みは評価カードの数値行など他の細部にも拡張可能。あわせて、協力者 Iruja のアセット変更2件（294a98a：bubble 305/197/749、nameFontSize 26、portrait 172/42/871×767、askPanel 35/119／ecdf9be：bubble 501/59/334、askPanel 845/364、evalCard 972/67、portrait と bubbleTopPadding・nameFontSize は初期値へ自己復帰）を validcheck のアセットモードで精査したところ、それぞれ検証11件・8件に抵触したため、従来の運用（v49・38b32bd と同じ）で抵触項目だけを初期値へ復帰させた（最終状態として bubbleX 16／bubbleY 92／askPanelX 800／askPanelY 92／evalCardY 448。portrait 一式と bubbleTopPadding・nameFontSize は ecdf9be 時点で初期値に戻っていた）。検証を通った bubbleWidth 334 と evalCardX 972 は保持し、幾何検証の ASSET_OVERRIDES を {bubbleWidth: 334, evalCardX: 972} へ更新（従来の bubbleTopPadding／askPanelY／nameFontSize の例外指定は不要になったため削除）。復帰後のアセットは検証 0 件。検証：スタブ両ビルド 0 エラー・0 警告、evalharness 既知ケース（Q8 好感度50 で +14 great）・simcheck・datacheck・testplaycheck（版数 v54 へ更新＋v54 のコードアサーション追加）・validcheck（自己テスト＋現行アセット 0 件・72チェック）・p2check・幾何検証すべて PASS。Unity エディタでの実確認は未済（override を ON にしてセリフだけ色が変わること、オフセットでセリフが微調整できること、初期状態では見た目が従来と同一なこと）
- v55：UI調整ツール本格化 第3段階（Phase 3・最終段階。これで本格化計画 Phase 1〜3 は完了）。変更は UiSettings.cs／MainGame.cs／UiSettingsWindow.cs／UiLayoutValidator.cs と新規 UiPngExporter.cs（＋.meta）、README と本書。①PNG出力：中央ペイン第2ツール列に「PNG出力（編集中）」「PNG出力（保存済み）」ボタンを追加（再生中は無効）。保存先は EditorUtility.SaveFilePanel、既定名は ui_preview_working/saved_<解像度>.png。描画は新規 UiPngExporter が担当：EditorSceneManager.NewScene（EmptyScene・Additive）で一時シーンを作り、専用レイヤー31に Canvas（ScreenSpaceCamera、worldCamera＝専用カメラ、planeDistance 10、CanvasScaler は ConstantPixelSize・scaleFactor 1）とカメラ（cullingMask はレイヤー31のみ、背景は透明）を構築。部品配置は UiSettingsWindow の ComputePvParts／PreviewBubbleLayout／PreviewSentenceHeight とサンプル文・パネル色規則（PvPanelColor）を共用（PvPart と各見積もりを internal 化）し、実物素材（背景・立ち絵は RawImage、パネルは rounded_panel.png から Sprite.Create でボーダー26／高さ80未満は10の9スライス、フォントは対象設定の baseFont 優先）でゲーム画面だけを組み立てる。部品名などの編集用注記ラベルは含めない。カメラを RenderTexture（出力解像度と同サイズ）へ Render し、ReadPixels→EncodeToPNG で保存。後片付け（RT・スプライト・撮影テクスチャの破棄、一時シーンの CloseScene、アクティブシーン復帰）は try/finally で保証し、例外時は理由をメッセージ欄へ出す。②グリッド／吸着：第2ツール列に「グリッド」トグルと間隔（8/16/32、設計単位）、「吸着」トグルを追加。グリッド線は DrawGrid がキャンバス内にだけ描き、画面上で 3px 未満の間隔では描かない。吸着は SnapDragValue でドラッグ結果の絶対値を間隔の倍数へ丸める（部品の移動・リサイズ・テキストのオフセットに適用。リサイズは吸着後に最小サイズでクランプ）。③整列：右ペインの現在矩形の下に「整列」節を追加。整列先は画面／他の部品（自分自身を除く）から Popup で選び、左端／水平中央／右端／上端／垂直中央／下端ボタンで、参照解像度の矩形から直接項目（X/Y）へ書き戻す（RecordUndo 対象）。X/Y の項目が無い部品（上部バーの横方向など）とテキスト選択中は無効表示。④デザイン設定の拡張：UiSettings に部品ごとのパネル背景色10項目を追加（bubblePanelColorOverride/bubblePanelColor、topBar〜、askPanelPanelColor〜、palettePanelColor〜、evalCardPanelColor〜。いずれも bool 初期値 false＋Color 初期値＝現在の実行時生成色と同値：吹き出し・パレット・評価カードは 0.98,0.96,0.90,0.97、上部バーの帯は 0.05,0.06,0.12,0.95、発言パネルは 0.10,0.11,0.18,0.96。透明度は色のアルファ）。MainGame は PanelCol(useOverride, settingColor, locked, fallback) ヘルパーで生成色の受け渡しを5箇所（TopBand／SpeechBubble／SayPanel／PalettePanel／EvalCard）だけ差し替え、全て OFF の初期状態では従来と完全同一。注意：MkPanel はシーン再利用時に色を変えない仕様のため、パネル色が効くのは新規生成時（従来の色の扱いと同じ）。プレビューは PvPanelColor で同じ規則を反映（ロック中は従来通りグレー表示が優先）。UiLayoutValidator に CheckPanelAlpha を追加：override ON かつロックされていない部品でアルファ < 0.2 なら検出（チェック数は条件付きで最大 +5。validcheck に自己テスト4件追加：0.10で検出／0.20以上は無事／OFFなら無事／ロック中は対象外）。⑤細かなテキストのマウス編集：左ペインの吹き出し配下を「名前テキスト」「セリフテキスト」の2行に分割し個別選択可能に（TreeTextRow）。PvPart に名前・セリフの表示矩形（nameRect／dlgRect、オフセット適用後・DrawPvBubble と同じ組み立て）を追加し、ComputePvParts で算出。プレビューの当たり判定はテキスト優先（セリフ→名前の順。吹き出し本体より先）で、ドラッグ（DragMode.TextDrag）は対応オフセットを ±100 でクランプして書き戻す（開始時に RecordUndo 1回、吸着も適用）。テキストにハンドルは付けず、選択中はテキスト矩形の枠だけを表示。ステータス行と右ペインの現在矩形はテキスト選択時にオフセット値を表示し、プロパティ先頭に選択中テキストの注記を出す。吹き出しロック中は選択のみでドラッグ不可。UiSettings.asset はこちらでは書き換えていない（新項目は Unity が初期値で補完。幾何検証は v55 新項目のアセット欠落を正常として扱うよう V55_NEW_FIELDS を追加）。データ・素材も無変更。着手時のリモート先行（658f7cc＋マージ 8aceff0：bubbleX 16→32、askPanelY 100→92）はいずれも検証を通ったため保持し、幾何検証の ASSET_OVERRIDES に bubbleX: 32 を追加した。復帰した項目はなし。検証：スタブ両ビルド 0 エラー・0 警告（スタブ追加は実在APIのみ：Camera／RenderTexture／CameraClearFlags／Texture2D.ReadPixels／Canvas.worldCamera・planeDistance・ForceUpdateCanvases／CanvasScaler.scaleFactor／GameObject.layer、EditorUtility.SaveFilePanel、EditorSceneManager.NewScene・CloseScene と NewSceneSetup／NewSceneMode、SceneManager.GetActiveScene・SetActiveScene・MoveGameObjectToScene、Scene.IsValid）、evalharness 既知ケース（Q8 好感度50 で +14 great）・simcheck・datacheck・testplaycheck（版数 v55 へ更新＋v55 のコードアサーション追加）・p2check・validcheck（自己テスト＋現行アセット 0 件・72チェック）・幾何検証すべて PASS。ドラッグ換算・吸着・整列の机上確認：テキストドラッグはプレビュー解像度座標の差分を sx/sy で設計単位へ戻してオフセットへ加算（部品ドラッグと同じ換算で解像度に依らない）、吸着は絶対値の丸めのため開始位置に依らず格子へ一致、整列は参照解像度の矩形＝設計座標そのもののため換算誤差なし。Unity エディタでの実確認は未済（特に PNG が正しい絵で出力されるか＝一時シーン＋カメラ方式はスタブで実挙動を検証できないため最優先、パネル専用色を ON にしたときの色と初期状態の同一性、名前・セリフのドラッグ、グリッド・吸着・整列の操作感）。
- v48：データ編集ツール第3段階（テスト再生）＋CS0117修正。これでデータ編集ツールは全段階完了。データ編集ウィンドウに「テスト再生」タブを追加：キャラ・開始位置（エルフはフェーズ＋フェーズ内の質問位置、他キャラは物語の質問位置）・好感度/信頼度/面白さ・エルフ用フラグ（helped_herb／confessed_well）を指定して「この条件で再生開始」で Play モードへ入る。受け渡しはプロジェクト直下の一時ファイル `TestPlayState.json`（.gitignore 済み）：ゲームは起動時に検出したら通常セーブを読まずにその状態から開始し、ファイルは読んだ時点で削除する（ワンショット消費）。書き出しから10分で失効し、再生終了時にはエディタ側（playModeStateChanged）でも自動削除されるため、通常起動に影響しない。**本番セーブ保護**：テスト再生中は SaveAffection が書き込みを一切行わない（抑止判断は新規 `Assets/Scripts/TestPlayState.cs` の ShouldSuppressSave を本体と検証で共用）。開始状態の検証・内部状態への反映・ask beat の開始位置計算も TestPlayState に集約し、ゲーム本体と testplaycheck ハーネスで共用。テスト再生中は画面左上に「🧪 テスト再生中（セーブされません）」の小バッジを表示（上部バー y0〜60 と吹き出し y92〜 の間の帯 y64〜90・x16〜280、幾何検証対象部品と重ならない固定配置、UiSettings 非依存）。あわせて実機報告のあった CS0117（`EditorGUILayout.Toolbar` は実在しない）を両ウィンドウとも `GUILayout.Toolbar` に修正。真因は editorcheck のスタブが実在しないAPIを定義していたことで、スタブも実APIに合わせて修正済み（教訓：スタブに実在しないAPIを定義しない。他の使用中 EditorGUILayout/GUILayout/EditorGUI/EditorUtility API は実在を棚卸し確認済みで、問題は Toolbar のみだった）。検証は testplaycheck 新設（全45項目 PASS：BuildJson→Parse 往復／期限切れ・不正・異常な有効期限の拒否／実データでの ApplyTo（エルフ第3章・好感度50・信頼度8・helped_herb→phase/flags/stats 反映とクランプ）／FindAskStartIndex／セーブ抑止／コード上の担保）、スタブ両ビルド 0 エラー、evalharness（+19 great／+12 clarify）・simcheck・datacheck・幾何検証の回帰全て従来通り（データファイル無変更）。Unity エディタでの実操作確認は未済（特に「指定した章・数値から始まること」と「テスト後に通常セーブが無事なこと」の2点は実機確認が必要）
- v47：データ編集ツール第2段階。データ編集ウィンドウに「シミュレータ」タブを追加（キャラ・質問・現在の好感度/信頼度/面白さを入力し、単語検索クリック・打って変換・自由ワードで文を組み立てて評価。スコアと理由・解析補正・最終delta・反応キー・実際の反応セリフ・3ステータスの変化予測・flag_on_good が立つかを表示）。前提として MainGame.DoSpeak の反応決定の純粋計算（delta算出・マイナス半減・反応キーの優先順位 confused > absurd > clarify > brief > offtopic > minimal・未知ワードの clarify 強制・fun/trust 増減・flag 到達判定）を `Assets/Scripts/ReactionResolver.cs` に切り出し、本体とシミュレータで共用（二重実装の禁止を実現）。挙動は不変で、検証は simcheck 新設（実データ＋共通計算で既知10ケース全 PASS：+19 great／−15 terrible／+2 brief／Q8 好感度50で +14 great／自由ワードのみ 0＋clarify／半減 −7／minimal／offtopic／absurd／Q5 もちろん で flag 到達）、evalharness 回帰従来通り、datacheck 全項目 PASS（データ無変更）、スタブ両ビルド 0 エラー、幾何検証 ALL PASSED。シミュレータは編集中データ（未保存分を含む）で計算し、ファイル書き込みはしない。テスト再生は次の段階。Unity エディタでの実操作確認は未済
- v46：データ編集ツール第1段階。エディタウィンドウ「RenaiProto2 > データ編集」（`Assets/Editor/DataEditorWindow.cs`、中核は Unity 非依存の `Assets/Editor/DataEditorCore.cs`）を追加。タブは3つ：キャラ・質問（基本情報＋質問文・話題タグ・期待する向き・short_ok・min_affection、タグと単語は既存語彙からの複数選択）、反応セリフ（キャラ×10キー、対応する表情を併記、追加・削除可）、単語辞書（176語の一覧・検索・追加・編集、カテゴリは8種プルダウン）。保存は「保存」ボタンで一括、未保存表示つき。保存時チェック（辞書にない単語の参照・未知の話題タグ・存在しない stage_id・単語の重複・必須項目の空欄・反応セリフの欠落）でエラーがあれば保存を止めて一覧表示する。書式保持はファイル別プロファイル（characters.json＝インデント1・キー順保持・blink 配下の配列内配列のみ inline・末尾改行なし／words.json＝インデント2・キー順保持・末尾改行なし）で、無編集の読み込み→保存がバイト同一になることを dev_checks/datacheck の往復テストで確認済み。保存前にプロジェクト直下 `DataBackups/日時/` へ自動バックアップ（直近20件、.gitignore 対象外）。検証は datacheck 全11項目 PASS（往復2・チェック4・バックアップ4＋正常系1）、スタブ両ビルド 0 エラー、幾何検証 ALL PASSED、評価回帰（+19 great／−15／+2 brief）従来通り。ゲーム本体の変更は版数表記のみ。シミュレータとテスト再生は後の段階。Unity エディタでの実操作確認は未済
- v45：UI調整ツール第3段階（レイアウト検証）。UI調整ウィンドウの下部に「検証を実行」ボタンと結果エリアを追加し、検証本体を `Assets/Editor/UiLayoutValidator.cs` に新設。UiSettings の現在値（プレビュー値）から MainGame の実行時レイアウト（吹き出し高さの組み立て・発言プレビュー・タブ折り返し・単語グリッド等）と同じ計算で矩形を再構成し、シーンの有無に依存しない決定的なチェックを行う。自動チェックは全70項目：画面への収まり、部品同士の重なり（対象ペアを限定し、立ち絵×パネル類・タイマー×吹き出し等の意図的な重なりはコードコメントに理由を明記して対象外）、親パネルからのはみ出し（パレット内9要素・発言パネル内5要素・評価カード内4要素・上部バー内3要素）、文字サイズに対する枠不足（想定最長文での概算。文字幅の見積もりは MainGame.TextWidthPx と同じ係数）、解像度変更時の崩れ（参照解像度・1920×1080・960×540 で再計算し、問題は解像度間で1件に集約）。自動化できない項目（スクロール動作・間隔の統一感・実フォントの折り返し・16:9以外の画面比・ロック中部品の目視・背景上の読みやすさ）は手動確認リストとして結果エリアに常時表示。ロック中の部品は設定値で判定できないため対象外とし、その旨と部品名を表示する。値を変更すると結果に「古い内容」印が付く。自己テスト（dev_checks/validcheck）で基準値＝問題0件、意図的に壊した値（paletteHeight=200／evalCardHeight=160／bubbleWidth=200）で検出、ロック時は対象外になることを確認済み。スタブ両ビルド 0 エラー、幾何検証 ALL PASSED、評価回帰（+19 great／−15／+2 brief）も従来通り。ゲーム本体の挙動は不変（版数表記のみ v45）。Unity エディタでの実操作確認は未済
- v44：UI調整ツール第2段階。エディタウィンドウ「RenaiProto2 > UI調整」（`Assets/Editor/UiSettingsWindow.cs`）を追加。UiSettings を部品タブ（吹き出し／立ち絵／上部バー／発言パネル／パレット／評価カード／共通）で編集し、Range 付き項目はスライダー、それ以外は数値入力。編集は SerializedObject 経由で作業コピー（プレビュー値）にだけ入り、「設定を保存」で CopySerialized によりアセットへ確定する（保存までは .asset を書き換えない）。変更項目は太字＋「未保存の変更あり（N項目）」表示、「推奨値に戻す」はクラス初期値（＝v42基準値）へ、「編集を取り消す」は保存済みへ戻す。プリセットは置かない（決定済み）。即時プレビューはシーン生成済み UI（Canvas→Root）がある場合だけ、部品ごとの主要な矩形（位置・大きさ）と文字サイズ、全体フォント・文字色を反映し、再生中・シーン未生成なら反映せず保存のみ（ウィンドウに明示）。余白・最小文字サイズ・参照解像度・タブ/単語ボタンの文字サイズ・列数/行数・立ち絵テクスチャ幅上限はプレビュー対象外（保存すれば実行時に反映）。ロック ON の部品は入力無効化＋「ロック中：シーン側が優先」表示でプレビュー適用からも外れる。「シーンの現在値を設定に取り込む」ボタンはロック中の部品について、シーンの矩形（デザイン座標換算）と Text のフォントサイズをプレビュー値へ取り込む（対象範囲はプレビューと同じ）。ゲーム本体の挙動は v43 と同一。スタブ両ビルド 0 エラー、UiSettings 全72項目とウィンドウ参照の一致、幾何検証・評価回帰を確認済み。Unity エディタでの実表示・実操作確認は未済
- v43：UI調整ツール第1段階。UIの配置・文字サイズ・フォントを UiSettings（ScriptableObject、実体は `Assets/Resources/settings/UiSettings.asset`、スクリプトは `Assets/Scripts/UiSettings.cs`）に集約し、MainGame のレイアウト数値を設定参照へ置換。MainGame は起動時に `Resources.Load<UiSettings>("settings/UiSettings")` で読み、無ければクラス初期値（＝v42 のコード内数値と同値）で動く。適用は部品単位（UiPart）に分け、ロック（〜Locked、初期値 OFF）が ON の部品は SetRect/SetRectA/SetRectForce の適用をスキップしてシーン側の値をそのまま使う。初期値から導出した矩形が v42 と完全一致することをスクリプトで検証済み。調整ウィンドウは第2段階、レイアウト検証は第3段階で未実装
- v42：「つぎへ」ボタンの重複を修正（FindNamed を再帰検索にし、BuildFrame／LayoutBubble で同名ボタンを1個だけ残す。MkButton 再利用時も表示文字を入れ直す）。性格文＋ステージ説明を吹き出しから外し（マップ画面で確認可、評価見出しだけ残す）、吹き出しの高さを実際の改行行数で決める FitWrapped を追加（LinesFor の見積もりでは人名の行またぎ分だけ1行足りなかった）。全316件のセリフで吹き出し下端は最大 y378。リザルト本文も SetFittedText で縮小。そのほかパレット／タブ／チップ／教えるパネル／バックログ／タイマーを監査し問題なし
- v41：検索バーの高さを 42→56 に拡大（入力文字 19→22px、ボタン文字 15→16px）。タブは y512・高さ52（ボタン25px・行間27）、グリッドは y570・高さ94（単語ボタン高さ約25px・文字15pxに微減）
- v40：単語検索欄をパレット最上段の横長バー（入力欄 540×42・文字19px、変換/そのまま使うボタンも右隣に同高42px・15px）へ移動・拡大。タブは y500・高さ54 に移動、グリッドは1ページ18語（6列×3行、ボタン寸法・文字サイズは不変）。検索欄・ボタン・タブ・グリッドの矩形は SetRectForce でシーン側にも反映する（ユーザー要望のレイアウト変更のため）
- v38：知らない言葉への対応を追加。(1)言い換え提案：検索時に WordSegmenter.Suggest が表記・読みの近い単語を候補として先頭表示。(2)聞き返し→学習：検索欄の「そのまま使う」で category=free の自由ワードをチップ化でき、発言すると反応が clarify（聞き返し）になり、次へ進む際に教えるパネル（意味の種類＋良い/普通/悪い）が出る。教えた言葉はセーブの learned 配列に保存され、起動時に語彙へ復元される（全リセットで消去）。自由ワードのみの文は -10 ではなく 0点＋聞き返し

## UI調整ウィンドウのエラー洗い出し一覧（v53）

v53 の修正時に、UiSettingsWindow.cs 全体を精査し、他のエディタファイルも grep レベルで走査した結果。判定は「修正済み／問題なしと判断（理由）／未修正（理由）」の3区分。

### UiSettingsWindow.cs（精査）

1. **GetTintedPanel のピクセル操作**：panelTex.GetPixels()／SetPixels()／Apply() が、読み取り不可（isReadable: 0）のテクスチャに対して例外になる。今回の不具合の真因。メソッドと tintCache を廃止し、GUI.color の色指定で描く方式へ変更した。ピクセル操作の呼び出しがウィンドウから消えたことは grep で確認済み。
2. **DrawPreviewArea の BeginGroup／EndGroup**：描画中の例外で EndGroup に到達できず GUIClip が不均衡になる。try/finally 化して EndGroup の実行を保証した。
3. **左右ペインの BeginScrollView／EndScrollView**：内容（部品ツリー・プロファイル欄・プロパティ・検証）の例外で EndScrollView に到達できない可能性があり、同じ不均衡のリスクがあった。内容を try/finally で囲み End を保証した。
4. **リフレクションのフィールドアクセス**：GetFloat／GetInt／GetBool／SetFloat／SetInt は FieldOf(name) が null（項目名の不一致）を返すと NullReferenceException になった。null ガードを追加（読み取りは既定値を返し、書き込みは何もしない）。現行の全項目名は実在を確認済みで、これは将来の改名等への保険。
5. **DrawLockRow の FindProperty**：結果が null のまま PropertyField へ渡すと例外になるため、null の場合は行を描かずに素通りするガードを追加した。
6. **素材読み込みの null**：bgTex／portraitTex／panelTex／fallbackFont は LoadAssetAtPath の結果が null になり得るが、背景は単色、立ち絵は単色ボックス、パネルは単色矩形へそれぞれフォールバック済み。フォントは PreviewFont が null になり得るが、GUIStyle.font への null 設定は Unity の仕様上許容され、既定フォントで描かれるため例外にはならない。
7. **0除算・負のサイズ・NaN**：プレビューの scale は 0.05 以上にクランプ、解像度換算の sx／sy は参照解像度を 100 以上にクランプしてから計算、行数見積もり（PreviewLines）は boxW<=0 をガード、立ち絵のテクスチャ寸法での除算は読み込めたテクスチャの寸法が 0 になることがない、評価カード描画の pvScale 除算は描画前にクランプ済みの値が入る。全て対処済みだった。
8. **フォント縮小ループの終了性**：PreviewBubbleLayout の while と PreviewFitLines／PreviewSentenceHeight の for は、いずれも最小フォントサイズ（1以上にクランプ）で必ず停止する。フォントサイズには UiSettings 側で Range（最大40）が付いており、反復回数にも上限がある。
9. **配列・辞書アクセス**：TreeRow の Parts[0〜6] は固定値で Parts は7件、Parts[selectedPart] の設定箇所は TreeRow とプレビューのヒット判定のみで範囲内、Labels は TryGetValue でガード、DrawField の FindProperty は null チェック済み。
10. **PvPanel の9スライス UV（26/64 固定）**：角の UV 割合が 64px 前提だが、実テクスチャは 64×64 で前提と一致している。仮にサイズが違っても例外にはならず、角の見た目が変わるだけ。
11. **プロファイル保存の同パス競合**：SaveProfile はサニタイズ済みの名前で CreateAsset するが、同パスに別種のアセットが既にある場合は CreateAsset が失敗し得る（例外ではなくエラーログ）。Profiles フォルダは本ツール専用で通常運用では発生しないため、対処は見送った。
12. **OnGUI 内のモーダルダイアログ**：プロファイル保存／削除・推奨値に戻す等の DisplayDialog はボタンのクリックイベント内で呼ぶ Unity 標準の使い方で、例外にはならない。

### 他のエディタファイル（grep レベルの走査）

13. **UiLayoutValidator.cs の解像度換算**：検証スケール sx／sy を `resList / (float)s.referenceWidth` の生値で計算しているため、アセットを直接編集して referenceWidth=0 にした場合、スケールが Infinity になり判定がおかしくなり得る（float 除算のため例外にはならない）。ウィンドウ側の計算は 100 以上にクランプ済み。実アセットは 1280 で発生しない。対処する場合は検証側にもクランプを入れる小修正で済む。
14. **DataEditorWindow.cs のテスト再生書き出し**：StartTestPlay の File.WriteAllText が try/catch の外にあり、書き込み失敗時は例外がボタンハンドラから伝播する。書き込み先はプロジェクト直下で通常は書き込み可能なため見送った。なおデータ読み込み（Load）は try/catch で保護済み。
15. **DataEditorWindow.cs／DataEditorCore.cs のその他**：Substring は全て長さガード付き、辞書アクセスは ContainsKey ガード付き、リスト走査はループ境界内、バックアップ剪定は Directory.Exists ガード付き。
16. **UiSceneBuilder.cs**：EncodeToPNG はコード生成した読み取り可能なテクスチャに対して使っており問題なし。LoadAssetAtPath<Sprite> と TextureImporter は null チェック済み。ピクセル操作はない。

## 素材の状態

- 立ち絵・表情差分：リーリア／レオ／ユイは v18、グリムは v21 で、提供されたイラスト（全身＋表情6種のシート）から切り出し、背景を自動除去して透過PNG化したものに差し替え済み
- 表情は6種（喜・楽・哀・怒・涙・通常）で、評価結果に連動して切り替わります
- 表情とシート位置の割り当ては、シートの並び順と表情の読み取りからの判断です。差し替え時は「どの位置がどの表情か」を必ず確認してください
- **ピピだけが従来素材のまま**で、表情差分がありません。イラストが用意されれば、同じ手順（切り出し→背景除去→ `pipi_*.png` 配置→ `characters.json` に expressions 登録）で対応できます

## 共同編集の運用ルール

- 作業前は必ず **Fetch → Pull** で最新を取り込む
- Pushの前にも fetch して、リモートが先行していないか確認する
- 同じファイル（特に `MainGame.cs`）を同時に編集すると競合（コンフリクト）しやすいので、大きな変更は担当を分ける
- 版を上げたら、`README_開き方.md` に変更点を追記し、タイトル画面の版数表記（MainGame.cs 内）も合わせる
- 開発側（むぎ）の変更は随時このリポジトリへ push されます

## 未確認事項・残課題

- Unityエディタ実機での最終表示確認は各自の環境で行う前提です（開発側ではUnityエディタを実行できないため、レイアウト計算のシミュレーションとモック描画で検証しています）。表示に問題があればスクリーンショットがあると確実です
- Godot版 v9 の実Windowsでの起動確認がまだ取れていません（Godot版側の課題）
- ピピの表情差分が未対応（上記「素材の状態」参照）

## 関連リポジトリ

- Godot版（原作）：`TeamKakkoKari/renai_proto2`（プライベート）
