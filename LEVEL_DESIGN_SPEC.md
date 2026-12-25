# Gravity BlockPuzzle — Level Design & Oyun Kuralları Spesifikasyonu

Bu doküman, projedeki gerçek C# implementasyonu incelenerek çıkarılmış mevcut oyun kurallarını, mekanik etkileşimlerini, koddan kesin olarak çıkarılamayan (**BELİRSİZ**) noktaları ve oyun mantığının `MonoBehaviour` / Unity fiziğine bağlı kısımlarını belgeler.

> [!NOTE]
> Kuralların dayandığı tüm dosya ve metot isimleri repo içindeki gerçek implementasyona referans verir. Kodda karşılığı net olmayan veya ölü/legacy kod yolu barındıran noktalar tahmin yürütülmeden **BELİRSİZ** olarak işaretlenmiştir.

---

## 1. Genel Bakış ve Yaşam Döngüleri

### 1.1 Oyun Yaşam Döngüsü (`GameState`)
- **Durumlar:** `Initialize -> Ready -> Playing -> LevelComplete -> Result`
- **Dayanak:** `Assets/Scripts/Core/StateMachine/StateMachine.cs` (`GameState`, `GameStateTransitionRules.Create`, `StateMachine<T>.TryTransition`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.TryTransitionGameState`, `PrototypeBoard.BeginLevelEntrance`, `PrototypeBoard.StartTimer`, `PrototypeBoard.Update`, `PrototypeBoard.FailLevel`, `PrototypeBoard.TryResumeAfterTimerExpiry`).
- **Kurallar:**
  - Sahne kurulduğunda durum `Initialize -> Ready` üzerinden başlar. Açılış animasyonunun bitmesi yalnızca girdi kilidini kaldırır; `Playing` durumuna **yalnızca** ilk hamleyle (`StartTimer`) veya süre bitimi sonrası devamla (`TryResumeAfterTimerExpiry`) geçilir. `Ready` durumunda da sürükleme yapılabilir; ilk sürükleme `Playing`'i başlatır.
  - Süre (`TimeLimit > 0`), oyuncu ilk geçerli parça sürüklemesini başlattığında veya ilk booster etkisini tetiklediğinde `PrototypeBoard.StartTimer()` ile başlar; ancak ilk hamleden önce level giriş animasyonu boyunca süre akmaz.
  - `LevelComplete` sadece tüm tahta parçaları `Despawned` olduğunda ve bekleyen reveal içeriği kalmadığında tetiklenir. Ayrı bir `CompleteLevel` metodu yoktur; geçiş `PrototypeBoard.Update` içinde `TryTransitionGameState(GameState.LevelComplete)` ile yapılır.
  - `Result` hem kaybetmede hem kazanmada kullanılır: `FailLevel` doğrudan `Result`'a geçer (süre bitiminde de revive penceresi `Result` durumunda açılır); kazanmada `LevelComplete -> Result` geçişi sahne değişiminde (`LoadWinScene`, `LoadNextLevel`, `EnterResultAfterDelay`) yapılır. Revive/continue alınırsa `Result -> Playing` geçişi `TryResumeAfterTimerExpiry` ile yapılır.

### 1.2 Parça Yaşam Döngüsü (`PieceState`)
- **Durumlar:** `Spawned -> Placed -> Dragging -> Falling -> HandoffToPhysics -> OpenFreefall -> Shredding -> Despawned`
- **Dayanak:** `Assets/Scripts/Gameplay/Pieces/PieceState.cs` (`PieceState`), `Assets/Scripts/Gameplay/Pieces/PieceModel.cs` (`PieceStateTransitionRules.Create`, `PieceModel.TrySetState`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.TryTransitionPieceState`).
- **İzin Verilen Geçişler (`PieceStateTransitionRules.Create`):**
  - `Spawned` -> `Placed`, `Despawned`
  - `Placed` -> `Dragging`, `Falling`, `HandoffToPhysics`, `Shredding`, `Despawned`
  - `Dragging` -> `Placed`, `Falling`, `HandoffToPhysics`, `Despawned`
  - `Falling` -> `Placed`, `HandoffToPhysics`, `Shredding`, `Despawned`
  - `HandoffToPhysics` -> `Placed` (yalnızca başarısız rezervasyonu geri alma), `OpenFreefall`, `Shredding`, `Despawned`
  - `OpenFreefall` -> `Shredding`, `Despawned`
  - `Shredding` -> `Despawned`
  - `Despawned` -> (ileri geçiş yok; havuzdan yeniden kullanımda yeni bir `PieceModel` oluşturulur)
- **Not:** Grid gravity `Falling` durumuna girmez. Düşen parça commit anında iniş hücresinde `Placed` olur; animasyonun sürüp sürmediği yalnızca `PieceGridFallView.IsAnimating` ile bilinir (§4.1).
- `OpenFreefall`'a yalnızca `HandoffToPhysics` üzerinden girilir.
- Yeni `PieceModel` `Placed` durumunda başlar; `Spawned` pratikte kullanılmaz.
- Aynı duruma tekrar geçiş `true` döner ve hiçbir şey yapmaz. Geçersiz geçişler durumu değiştirmez; `[PieceState] Rejected transition` uyarısını `PrototypeBoard.TryTransitionPieceState` basar.

---

## 2. Grid ve Tahta Topolojisi

### 2.1 Çift Katmanlı Grid Yapısı (Coarse vs. Fine Grid)
- **Kural:** Tahta, seviye tanımında coarse (kaba) hücrelerle (`boardColumns` x `boardRows`) tanımlanır; çalışma anında her coarse hücre `subdivisions x subdivisions` alt hücreye (fine cell) bölünür.
- **Dayanak:**
  - `Assets/Scripts/Level/GravityLevelDefinition.cs` (`boardColumns` min 3 varsayılan 5, `boardRows` min 3 varsayılan 7, `subdivisions` `[Range(2, 8)]` varsayılan 4, `FineColumns`, `FineRows`, `GravityGridMetrics.FineCellsPerGridCell = 4`). Fine hücre boyutu ayrı bir alan değildir; `GravityLevelGridCoordinates` içinde `1f / subdivisions` olarak hesaplanır.
  - `Assets/Scripts/Core/Grid/GravityBoardGrid.cs` (`GravityBoardGrid`, `Columns`, `Rows`, `GetCellState`).
  - `Assets/Scripts/Core/Grid/GravityLevelGridCoordinates.cs` (`WorldToFineCell`, `FineCellToWorld`).
- **Detaylar:**
  - Dünya uzayında coarse hücre boyutu `1.0f` birim kabul edilir; toplam tahta genişliği `boardColumns`, yüksekliği `boardRows` birimdir ve merkez `(0, 0)` noktasına hizalıdır (`FineCellToWorld`: `(x + 0.5f) * fineCellSize - columns * 0.5f * cellSize`).
  - Fine grid koordinatları `(0, 0)` sol-alt köşeden `(FineColumns - 1, FineRows - 1)` sağ-üst köşeye gider.
  - Grid sınırlarının dışındaki her fine koordinat `GravityBoardGrid.GetCellState` tarafından otomatik olarak `GridCellState.Blocked` döner.

### 2.2 Hücre Durumları (`GridCellState`)
- **Dayanak:** `Assets/Scripts/Core/Grid/GridCellState.cs`, `Assets/Scripts/Core/Grid/GravityBoardGrid.cs` (`TryPlace`, `TryMove`, `TryMoveIgnoringPiece`, `TryMoveGroupIgnoringMembers`, `CheckGroupPlacementIgnoringMembers`, `TryReserve`, `TryReleaseReservedCells`); tahta seviyesinde `PrototypeBoard.TryReservePieceInGrid`.
- **Durumlar:**
  - `Empty`: Boş, geçilebilir hücre.
  - `Blocked`: Duvar, harita dışı kesim (`inactiveBoardCells`/`inactiveFineCells`) veya engel (`ObstacleDefinition`) tarafından kalıcı kapatılmış hücre.
  - `Occupied`: Aktif bir tahta parçasının (`Placed`, `Dragging`, `Falling`) işgal ettiği hücre; `occupantIds[x, y]` parça kimliğini tutar.
  - `Reserved`: Shredder'a teslim edilen veya fizik geçişindeki parçalar için ayrılmış hücre (`TryReserve`); diğer parçalar tarafından işgal edilemez.

### 2.3 Harita Şekli (Map Shape / Pasif Hücreler) ve Çıkış Genişliği (`exitWidth`)
- **Dayanak:**
  - `Assets/Scripts/Core/Grid/LevelBoardSnapshotBuilder.cs` (`Build`, `MarkInactiveCells`).
  - `Assets/Scripts/Level/GravityLevelRuntime.cs` (`CreateBoardBackground`, `CreateBoardFrame`, `CreateMapCollisionBlocks`, `IsBottomExitCell`).
  - `Assets/Scripts/Level/GravityLevelDefinition.cs` (`inactiveBoardCells`, `inactiveFineCells`, `exitWidth`).
- **Kurallar:**
  - `inactiveBoardCells` (coarse) veya `inactiveFineCells` (fine) listesindeki hücreler `LevelBoardSnapshotBuilder.Build` sırasında `GridCellState.Blocked` olarak işaretlenir ve arka plan/çerçeve geometrisinden çıkarılır.
  - `CreateMapCollisionBlocks`, harita çevresi ve kesilmiş köşeler için statik duvar (`Map Collision`) collider'ları oluşturur. Yalnızca alt kenarda `IsBottomExitCell` (`cell.y < 0` ve X aralığı `[-exitWidth/2, exitWidth/2]` ile kesişenler) açık bırakılır.
  - **Önemli Fark:** `exitWidth`, yalnızca görsel alt çerçeveyi ve fiziksel `Map Collision` boşluğunu etkiler (`GravityLevelRuntime.CreateBoardFrame` & `CreateMapCollisionBlocks`). Değer `[0.75, boardColumns - 2 * frameThickness]` aralığına sıkıştırılır. Authored çerçeve modülleri kullanıldığında ve alt kenar parçaları çizilmediğinde (`CreateSceneTunaFrame`) çerçeve `exitWidth`'i kullanmaz. Grid üzerindeki shredder giriş kabulü (`ShredderCatchZone`) `exitWidth` değerini değil tam tahta genişliğindeki aktif sütunları kullanır.

### 2.4 Engeller (`ObstacleDefinition`) ve Pinler (`PinDefinition`)
- **Engeller (`ObstacleDefinition`):**
  - **Dayanak:** `Assets/Scripts/Core/Grid/LevelBoardSnapshotBuilder.cs` (`MarkObstacles`), `Assets/Scripts/Level/GravityLevelRuntime.cs` (`CreateObstacles`), `Assets/Scripts/Presentation/Views/LevelRuntimeRoot.cs` (`RentObstacleCollision`).
  - **Kurallar:** `usesGridCells == true` ise `gridCell` ve `sizeInGridCells` (coarse) `subdivisions` ile çarpılarak fine grid'de `Blocked` işaretlenir. `usesGridCells == false` (legacy) ise `centreCell` etrafında `sizeInFineCells` boyutu kadar `Blocked` işaretlenir. Her iki yolda da `quarterTurns % 2 != 0` ise en-boy yer değiştirir.
- **Pinler (`PinDefinition`):**
  - **Dayanak:** `Assets/Scripts/Level/GravityLevelRuntime.cs` (`CreatePin`), `Assets/Scripts/PrototypeBootstrap.cs` (`CreateStaticCircle`).
  - **BELİRSİZ / Ölü Kod Durumu:** `PinDefinition` sahnede üzerinde `CircleCollider2D` olan statik bir daire objesi oluşturur (`CreateStaticCircle`). Pinlerin tek başka etkisi, `GravityLevelDefinition.CountOpenEmptyBottomRows` hesabında içerik sayılmalarıdır (shredder düşme boşluğunu etkiler). `LevelBoardSnapshotBuilder` `level.pins` listesini okumaz ve `GravityBoardGrid` üzerinde `Blocked` işaretlemesi yapmaz. Normal grid oyununda parçaların collider'ları kapalı ve `Body.simulated = false` olduğu için pinlerin mevcut grid/yerçekimi/sürükleme kurallarına etkisi **yoktur**.

### 2.5 `PieceCellType.Hook` Hücreleri
- **Dayanak:** `Assets/Scripts/Level/GravityLevelDefinition.cs` (`PieceCellType`), `Assets/Scripts/Core/Grid/LevelBoardSnapshotBuilder.cs` (`HasBlockCells`, `CreatePieceModel`), `Assets/Scripts/Gameplay/Pieces/RuntimePieceFactory.cs` (`BuildPartGeometry`).
- **Kurallar:**
  - `LevelBoardSnapshotBuilder.HasBlockCells`, en az bir `PieceCellType.Block` hücresi olmayan tanımları grid dışı / sahipsiz sayar ve `PieceModel` oluşturmaz.
  - Ancak parçada en az bir `Block` varsa `CreatePieceModel`, `definition.cells` içindeki **tüm** hücreleri (hem `Block` hem `Hook`) `PieceModel.LocalCells` içine dahil eder; yani `Hook` hücreleri de `GravityBoardGrid` üzerinde yer kaplar ve `RuntimePieceFactory.BuildPartGeometry` içinde ayrı `Hook Cell` görsel/collider alt objesi üretir.
  - `Hook` hücreleri `progressUnits` hesabına ve tam coarse modül birleştirmesine katılmaz; brick-atlas silüet yolunu da devre dışı bırakır (`RuntimePieceFactory`).
  - **BELİRSİZ:** Bu görsel/ilerleme farkları dışında `Hook`'un oynanışta özel bir kuralı yoktur; hangi mekanik niyetiyle eklendiği belirsizdir.

---

## 3. Oyuncu Hamleleri (Seçim, Sürükleme, Hizalama ve Bırakma)

### 3.1 Parça Seçimi (`TrySelectPiece`)
- **Dayanak:** `Assets/Scripts/PuzzleDragController.cs` (`Update`, `TrySelectPiece`, `TryResolveGridPieceAt`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.CanBeginPieceInteraction`, `TryBeginPieceDrag`).
- **Kurallar:**
  - Tıklanan dünya konumu `GravityLevelGridCoordinates.WorldToFineCell` ile fine grid hücresine çevrilir ve `Grid.TryGetOccupantId` üzerinden parça bulunur (Raycast/Collider üzerinden değil!).
  - Level çalışmıyorsa (`IsLevelRunning`: `Ready` veya `Playing` değilse), giriş animasyonu kilidi aktifse, Hammer/Rocket hedefleme modu açıksa veya booster ilk-kullanım tutorial'ı sürüklemeyi kilitliyorsa sürükleme başlamaz. `Ready` durumunda sürükleme yapılabilir.
  - Parça veya aynı `PieceJointGraph` grubundaki **herhangi bir ortak parça** şu koşullardan birini ihlal ediyorsa seçim reddedilir (`PrototypeBoard.CanBeginPieceInteraction` & `TryBeginPieceDrag`):
    1. `IsMovementLocked` (`Ice`, `Lock`, `Rope`) ise.
    2. `IsShredderInteractionLocked` (`HandoffToPhysics`, `OpenFreefall`, `Shredding`, aktif freefall/shredding kaydı) ise.
    3. `RevealAreaCoordinator.CanBeginInteraction(member)` `false` dönüyorsa (ör. kapalı/kısmen açık kutu içi veya engele dayanmamış kutu içeriği).
    4. Üyelerden biri `Placed` veya `Dragging` durumunda değilse. Düşüş animasyonu süren parça `Placed` olduğu için yakalanabilir; görseli anında commit edilmiş hücresine oturur (görsel fark grid hamlesine çevrilmez).
  - `TryBeginPieceDrag` geçip seçilen parça tahtada hareket edebiliyorsa (`HasValidIdleHintMove(piece)` veya ilk grid adımı `TryCommitSelectedStep`) `PrototypeBoard.StartTimer()` çağrılır (timer başlar, `Playing`'e geçilir). Tamamen sıkışmış veya kilitli parçaya dokunmak timer'ı başlatmaz ve idle-hint sayacını sıfırlamaz.
  - Sürükleme başlarken grup üyeleri `PieceState.Dragging` durumuna geçer, ancak grid üzerindeki `Occupied` hücreleri **korunur**.

### 3.2 Grid Üzerinde Sürükleme ve Köşe Yuvarlama (Sub-Cell Stepping & Beveling)
- **Dayanak:** `Assets/Scripts/Core/Simulation/DragMoveResolver.cs`, `DragSessionState.cs`, `Assets/Scripts/Core/Grid/FineGridDragStepper.cs` (`TryGetTraversalSteps`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.TryApplyDragDeltaFixed`, `CanMovePiece`, `CanMovePieceGroupBy`), `Assets/Scripts/PuzzleDragController.cs` (`TryMoveSelectedPieceOnGrid`, `FinishFallsCrossingSelection`).
- **Kurallar:**
  - Hareket fine-cell adım adım (`1` fine hücre) ve `1/65536` fine hücre tamsayı hassasiyetiyle (`DragSessionState.FixedScale = 65536`) hesaplanır. Çok hücreli diyagonal farklarda `FineGridDragStepper` önce büyük ekseni dener; eşitlikte X eksenine öncelik verir.
  - Birleşik parçalarda (`PieceJointGraph`) tüm grup aynı `(dx, dy)` ötelemesiyle `DragMoveResolver` → `Grid.CheckGroupPlacementIgnoringMembers` üzerinden kontrol edilir.
  - **Düşen parçanın boşalttığı yol hemen açıktır:** Sürükleme, düşüş animasyonunu beklemez. Sürüklenen grup, animasyonu süren bir düşüşün kalan görsel aralığına girerse o düşüş görsel olarak anında inişine tamamlanır (`FinishFallsCrossingSelection`). Bu yalnızca görseldir; kural yalnız grid'e bakar.
  - **Serbest Düşüş / Shredding Alanı Engeli (`PrototypeBoard.CanMovePiece`):** Tahta dışındaki `OpenFreefall` / `Shredding` parçaların ayak iziyle çakışan hareketlere ve `RevealAreaCoordinator.CanMovePiece` engellerine izin verilmez.
  - **1:1 Köşe Yuvarlama (Beveling / Funneling - `DragMoveResolver.TryResolveBlockedAxis`):** Ana eksen tıkandığında ve parça bir alt hücre sınırını `AxisDeadzoneTicks` (`1310` tick ≈ `0.02` fine hücre) üstünde aşmışsa, tek fine hücrelik kaydırmayla diğer eksende yol açılıyorsa sistem parçayı `1` fine hücre yana kaydırarak köşeden geçmesine yardım eder.
  - Tam fine hücre dışında, seçili parça fine hücre biriminde `±65535/65536` aralığında görsel alt-hücre kaydırması tutabilir (`DragSessionState.RemainderTicks` → `fineDragRemainder`; sınır adımı başarısız olduğunda sıkıştırılır); ancak **tüm oyun kuralları fine grid koordinatı üzerinden işler**.
  - Bir engele veya kilitli parçaya çarpıp başladığı hücrede kalan sürüklemelerde çekilen mesafe yeterliyse (`PuzzlePiece.IsBlockedDragAttempt`) bırakma anında titreşim geri bildirimi (`PlayRejectShake`) tetiklenir.

### 3.3 Bırakma ve Kanonik Hizalama (Canonical Snap Release)
- **Dayanak:** `Assets/Scripts/Core/Simulation/ReleaseSnapResolver.cs`, `DragMoveResolver.cs` (`CanTraverseGroupTo`), `Assets/Scripts/Core/Grid/GridReleaseSnapPlanner.cs` (`IsCanonicalAnchor`, `CollectCanonicalCandidates`), `Assets/Scripts/PrototypeBootstrap.cs` (`TryCommitCanonicalSnapRelease`, `TryRestoreDragEndFallback`, `TryResettlePendingCanonical`), `Assets/Scripts/PuzzleDragController.cs` (`CommitDragEnd`).
- **Kurallar:**
  - Parça bırakıldığında (`CommitDragEnd`), yalnızca altındaki grid boşsa değil **kanonik (coarse grid hizalı) koordinata** oturmak zorundadır: `Anchor.X % subdivisions == 0 && Anchor.Y % subdivisions == 0` (`GridReleaseSnapPlanner.IsCanonicalAnchor`).
  - Bırakmada seçili parçanın anchor'ı için kanonik adaylar şu sırayla denenir (`GridReleaseSnapPlanner.CollectCanonicalCandidates`): yuvarlanmış hedef, görsel ve grid anchor'ını çevreleyen köşeler, son kanonik sürükleme noktası, kanonik başlangıç noktası, ardından ±2 coarse hücrelik 5x5 tarama. Birleşik grupta önce tüm üyelerin kanonik kalması şartı aranır, bulunamazsa bu şart olmadan tekrar denenir.
  - Parça grubu yalnızca mevcut konumdan aday konuma engel aşmadan (`CanTraversePieceGroupTo`) ulaşabiliyorsa oraya oturur; duvar/parça arkasından ışınlanamaz.
  - **Fallback Sırası (`TryRestoreDragEndFallback`):** Geçerli hiçbir kanonik aday bulunamazsa sırasıyla (1) son kanonik sürükleme noktası (`lastCanonicalDragAnchor`), (2) sürükleme başlangıç noktası (`selectedPieceStartAnchor`) — ikisi de yalnızca kanonikse ve oraya engelsiz ulaşılabiliyorsa — veya (3) mevcut konum denenir. (3) kanonik olmayabilir; bu durumda parça bekleme listesine alınır (`pendingCanonicalResettlePieces`) ve engel kalkınca her yerçekimi çözümünde aynı snap kurallarıyla en yakın ulaşılabilir kanonik noktaya oturtulur (`TryResettlePendingCanonicalPieces`). Kanonik snap başarısız olduğunda, geri dönüş başarılı olsun olmasın `PlayRejectShake` oynatılır.
  - **Mid-Drag Shredder Yakalaması:** Sürükleme sırasındaki seçili parça ve aynı `jointGroup` içindeki ortakları `Dragging` durumundadır; `MapExitResolver` yalnızca `Placed` durumunu kabul ettiği ve `IBoardRuleQueries.CanAdmitToMapExit` seçili parçaları kapattığı için sürüklenen parça bırakılana kadar shredder'a alınmaz (`KnownIssues.md` ile uyumlu). Parça ancak bırakıldıktan sonra alt çıkıştan yakalanır.

---

## 4. Yerçekimi (Gravity) Sistemi

### 4.1 Çözüm, Sıralama ve Eşzamanlı Düşüş
- **Dayanak:** `Assets/Scripts/Core/Simulation/BoardSimulationResolver.cs`, `GravityResolver.cs`, `MapExitResolver.cs`, `Assets/Scripts/Core/Simulation/IBoardRuleQueries.cs`, `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.TryResolveSimulation`), `Assets/Scripts/PuzzleDragController.cs` (`AdvanceGridGravityPresentation`, `PlayResolvedGravityMoves`).
- **Kurallar:**
  - Yerçekimi ve harita çıkışı saf C# çekirdekte (`BoardSimulationResolver`) **tek adımda tahta durana kadar** birlikte çözülür; sonuç animasyon zamanlamasından ve tahta dışı fizik gövdelerinden bağımsızdır (ADR-010).
  - Çözüm yalnızca olaylarla tetiklenir: `WakeUpGravity`, tahta doluluk değişikliği, oyun durumu ve giriş kilidi değişikliği. Boştayken ve tahta dışı freefall parçaları varken `FixedUpdate` kural polling'i yapmaz.
  - Katılım: parça `Placed` olmalı, çalışan bir runtime parçası olmalı, `IsShredderInteractionLocked` olmamalı ve `CanPieceParticipateInGravity` (`IsMovementLocked` değil, `RevealAreaCoordinator.CanParticipateInGravity`) geçmeli. Joint grubunun **herhangi** bir üyesi geçmezse tüm grup düşmez. Animasyon durumu katılımı etkilemez.
  - **Öncelik:** İniş Y'si en düşük grup önce commit edilir; eşitlikte en küçük parça kimliği kazanır. Her çıkış commit'inden sonra sayaçlar düşer ve yerçekimi yeniden çözülür.
  - Grup tek parça gibi düşer: herhangi bir üyenin altındaki destek tüm grubu durdurur. Aşağı her adımda `PrototypeBoard.CanMovePiece` (yalnızca reveal alanları ve hareket kilitleri; fizik gövdeleri sorulmaz) kontrol edilir.
  - **Eşzamanlı Düşüş (görsel):** Çekirdek hamleleri parça bazında birleştirilir ve commit sırasıyla oynatılır. Altındaki off-board freefall/besleme gövdesi veya daha yavaş düşüş varsa görsel Y, alt parçanın tepe Y'sinin üzerinde kelepçelenir (`PieceGridFallView.SetVisualFloorCenterY`, bekleme zaman aşımı `MaxOffBoardVisualWaitSeconds = 2.5f`); sürükleme önceliği kesişen görsel kelepçeleri anında bitirir.

### 4.2 Kanonik Y Kırpma vs. Shredder Altı Takip
- **Dayanak:** `Assets/Scripts/Core/Simulation/GravityResolver.cs` (`TryPlanGroupFall`, `TryTrimToCanonicalY`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.HasTransitiveShredderSupportBelow`).
- **Kurallar:**
  - Normal tahta içi düşüşlerde grup hedefi, hedefin üstündeki **yerleşimi geçerli olan ilk** kanonik Y satırına kırpılır ki parçalar coarse grid arasına takılı kalmasın. O satır doluysa daha üstteki kanonik satırlar denenir; hiçbiri uygun değilse grup o çözümde düşmez.
  - **İstisna:** Grubun altında (doğrudan veya zincirleme olarak) shredder'a teslim edilen (`Reserved` / `HandoffToPhysics` / `Shredding` veya off-board `OpenFreefall`) bir parça varsa (`HasTransitiveShredderSupportBelow`), kırpma uygulanmaz; grup altındaki shredder akışını tam fine-cell hassasiyetle takip ederek `Y = 0` çıkışına kadar inebilir.

---

## 5. Shredder Kuralları

### 5.1 Shredder Yerleşimi ve Geometri
- **Dayanak:** `Assets/Scripts/Level/GravityLevelRuntime.cs` (`CreateShredders`, `CreateShredderCatchZone`), `Assets/Scripts/Gameplay/Shredder/ShredderWheelLayout.cs` (`Compute`), `Assets/Scripts/Level/GravityLevelDefinition.cs` (`GravityGridMetrics.EffectiveShredderDropBelowBoard`, `CountOpenEmptyBottomRows`), `Assets/Scripts/Config/ShredderConfig.cs`.
- **Kurallar:**
  - Shredder tekerlekleri, `level.shredderCount` veya `level.shredders` dizisinden bağımsız olarak tüm `boardColumns` genişliğini kaplayacak şekilde birbirine değen tam sıralı tekerlekler olarak dizilir (`ShredderWheelLayout.Compute`).
  - Tekerleklerin merkezi, tahtanın alt kenarının (`BoardBottomY`) `EffectiveShredderDropBelowBoard + WheelRadius` kadar altındadır. `CountOpenEmptyBottomRows`, tahtanın altında hiçbir içerik (parça, pin, pasif hücre) bulunmayan **aktif ve boş** satırları sayar ve düşme boşluğunu bu kadar azaltır; pasif hücreler (`inactiveBoardCells` / `inactiveFineCells`) içerik sayılır ve sayımı durdurur.
  - `GravityLevelDefinition.shredderCount` hiçbir yerde okunmaz (ölü alan). `shredders` dizisi yalnızca level editör penceresi (`GravityLevelEditorWindow`) tarafından okunur; çalışma anında kullanılmaz.

### 5.2 Harita Çıkış Kabulü (Map-Exit Admission / `OpenFreefall`)
- **Dayanak:** `Assets/Scripts/Core/Simulation/MapExitResolver.cs`, `BoardSimulationResolver.cs`, `Assets/Scripts/PrototypeBootstrap.cs` (`IBoardRuleQueries`, `OnPieceCommittedMapExit`), `Assets/Scripts/BlockShredder.cs` (`BeginCommittedOpenFreefall`), `Assets/Scripts/PuzzleDragController.cs` (`BeginCommittedOffBoardFreefall`).
- **Bir parçanın shredder'a girebilmesi (ve `OpenFreefall`'a geçmesi) için tüm koşullar:**
  1. Sahnede aktif shredder bölgesi (`ShredderCatchZone`) bulunmalı.
  2. Parça durumu `Placed` olmalı (düşüş animasyonu süresi kuralı geciktirmez). **Seçili/sürüklenen parça (`IsSelected`) bırakılana kadar atlanır.**
  3. `IsMovementLocked` (`Ice`, `Lock`, `Rope`) veya `IsShredderInteractionLocked` olmamalı.
  4. Reveal alanı koordinatörü serbest düşüşe izin vermeli (`CanParticipateInGravity` — kapalı/kısmi kutu içinde kilitli olmamalı).
  5. **Tüm Alt Dalların Açık Olması (`MapExitResolver`):**
     - Parçanın her alt-uzantısı/kolu kontrol edilir: `Y = 0`'a basmayan bir kolun altındaki sütun `Y = 0`'a kadar tamamen boş (veya aynı parçanın hücresi) olmalı; birleşik ortak da engel sayılır, o sütun shredder şeridinde olmalı ve donmuş olmamalıdır. Kolun altında herhangi bir yükseklikte engel, başka parça veya donmuş bölüm varsa parça shredder'a **giremez**.
     - `cell.Y == 0` noktasındaki sütunlarda o coarse sütundaki `FrozenShredder` bölümü donmuşsa (`PrototypeBoard.IsShredderFineColumnFrozen`) giriş **tamamen engellenir**.
     - En az bir hücresi aktif (donmamış) bir `Y = 0` shredder sütununa basıyor olmalıdır.
  - **Öncelik ve Sayaçlar:** Aynı adımda birden fazla parça uygunsa önce en düşük dünya `Y` hücresine sahip parça, eşitlikte en küçük kimlik seçilir. Çıkış commit edildiği anda `Grid.ClearPiece` çalışır, `DestroyedPieceCount` artar; `Ice`, `Box` ve `FrozenShredder` sayaçları hemen düşer ve `Key`/`Scissor` kimlikleri tüketilmiş işaretlenir.
- **Birleşik Blok (Combined Block) Çıkış Kuralı (ADR-009, ADR-012):**
  - Birleşik bloğun shredder'a değen üyesi, yukarıdaki koşulları sağlıyorsa ve **bütün ortakları da arkasından inebiliyorsa** `OpenFreefall`'a geçer.
  - Ortaklardan biri engele, başka parçaya, donmuş şeride, kapalı kutuya veya kendi kilidine (`Ice`/`Lock`/`Rope`) takılıysa **hiçbir üye çıkmaz**, bağ kopmaz; blok tahtada bütün kalır (`MapExitResolver.CanPartnersFollow`).
  - Bağı (joint) kural olarak çekirdekte çıkış anında kopar (`PieceJointGraph.RemoveJointsForMember`). Yay görseli üyeyle birlikte iner (`OnBeforePieceExitMap` → `JointSpringPresenter.PrepareForShredder`) ve kesici hizasına gelince kopma efektiyle kopar (`BlockShredder.TickFreefallPieces`).
  - Diğer üyeler yerçekimiyle arkasından düşer ve tek tek girer.

### 5.3 `OpenFreefall` -> `Shredding` Aşamaları (Sunum)
- **Dayanak:** `Assets/Scripts/BlockShredder.cs` (`BeginCommittedOpenFreefall`, `TickFreefallPieces`, `LimitFreefallDescentAboveObstacles`, `TryCaptureFreefallPieceAtCutter`, `FeedPieceIntoShredder`), `Assets/Scripts/PuzzlePiece.cs` (`TryBeginOffBoardFreefallShredding`).
- **Kurallar:**
  - Çekirdek harita çıkışını (`OpenFreefall`) commit ettikten sonra parça düşüş animasyonunu tamamlayınca (ya da zaten `ExitAnchor`'daysa hemen) `BlockShredder.BeginCommittedOpenFreefall` üzerinden görsel serbest düşüşe devredilir. Bu aşama görsel sunumdur; grid hücrelerini veya sayaçları yeniden değiştirmez.
  - Parça `ShredderPhysicsFreefall` fizik katmanında (`KeepFreefallVertical` ile X ekseni ve rotasyon kilitli, yalnızca dikey `Dynamic` düşüş) ivmelenir; hızı `PhysicsFreefallMaxSpeed` ile sınırlanır.
  - Aynı anda düşen veya altta beslenen başka bir parça varsa üstteki parça onun tepesine bindirilmez (`LimitFreefallDescentAboveObstacles` hız ve konumu üstte tutar).
  - Parçanın en alt kenarı `cutterSeamY = ShredY - WheelRadius * GearClippingRatio` sınırını geçtiğinde (`TryCaptureFreefallPieceAtCutter` → `PuzzlePiece.TryBeginOffBoardFreefallShredding`):
    - **`Ice`/`Box`/`FrozenShredder` sayaçları harita çıkışında sayıldığı için burada ikinci kez artırılmaz; ancak `Key`/`Scissor` uçuş animasyonları (`NotifyPieceDestroyed`) bu anda kesici hattından başlatılır** (kilidin varışta açılması ADR-006/ADR-007'yi korur).
    - `PieceState.Shredding` durumuna geçilir ve `FeedPieceIntoShredder` korutini parçayı kinematik olarak aşağı çekip render seviyesinde keser (`clipBounds`, voxel VFX ve ses). Maksimum güvenlik süresi `FeedPieceIntoShredder` içinde yerel `maxTime = 6.0f` değeridir.
  - Feed bittiğinde `TryDespawnPieceFromGrid` çalışır ve parça havuza iade edilir (`PieceState.Despawned`).

### 5.4 Kaldırılan Legacy Fizik Yolları (3c)
- `ShredderPhysicsIsland`, `BlockShredder.TryCapturePiece`, `ShredderCatchZone.ContainsMapExitFootprint`, `PrototypeBoard.TryEnterOpenFreefallAtMapExit` ve `PuzzlePiece.AdvanceShredderGridReleaseFrontier` kalıntıları 3c aşamasında temizlenmiştir; harita çıkışı yalnızca `BoardSimulationResolver` → `BlockShredder.BeginCommittedOpenFreefall` hattından ilerler.

### 5.5 Shredder Combo Sistemi
- **Dayanak:** `Assets/Scripts/Infrastructure/Services/SoundFeedbackRuntime.cs` (`ShredderPieceCompleted`, `NextShredderComboStep`), `Assets/Scripts/Config/SoundFeedbackConfig.cs` (`shredderComboResetSeconds` = 1.2, `shredderComboSemitoneStep`, `shredderComboMaxSteps` = 7), `Assets/Scripts/BlockShredder.cs` (feed bitişi).
- **Kurallar:** Bir parçanın kesimi **bittiğinde**, öncekinin üzerinden `shredderComboResetSeconds` geçmemişse combo adımı artar (en fazla `shredderComboMaxSteps`). Adım ses perdesini yükseltir; ayrıca parlama, kıymık efekti, tekerlek hızı ve bitiş flaşı da adıma göre ölçeklenir. Skor, ekonomi veya süreye etkisi yoktur.

---

## 6. Blok Modifier'ları, Engeller, Reveal Alanları ve Booster'lar

### 6.1 Normal Blok (`PieceSpecialBlockType.Normal`)
- **Dayanak:** `Assets/Scripts/Level/GravityLevelDefinition.cs`, `Assets/Scripts/PuzzlePiece.cs`.
- Ek kilidi veya sayacı yoktur; sürüklenebilir, yerçekimiyle düşer, shredder'a girebilir, Rocket ile kaldırılabilir, Hammer ile hücre hücre kırılabilir.

### 6.2 Buzlu Blok (`frozenMoveCount > 0`)
- **Dayanak:** `Assets/Scripts/PuzzlePiece.cs` (`UsesIceCountdown`, `ConfigureFreeze`, `RefreshFreezeState`, `TryChipIceWithHammer`, `IsMovementLocked`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.DestroyedPieceCount`).
- **Kurallar:**
  - Belirleyici olan yalnızca `frozenMoveCount > 0` değeridir; `specialBlockType` ne olursa olsun bu değer pozitifse parça buzlu başlar (`UsesIceCountdown` her tip için `true` döner). `PieceSpecialBlockType.Ice` olup `frozenMoveCount = 0` olan parça buzlu **değildir**.
  - Buzlu parça **kilitlidir** (`IsFrozen` -> `IsMovementLocked = true`): Sürüklenemez, yerçekiminden etkilenmez (altı boşalsa bile havada asılı kalır), shredder'a giremez, Rocket ile hedeflenemez.
  - Kalan buz sayacı: `Mathf.Max(0, frozenUntilDestroyedCount - (board.DestroyedPieceCount + hammerIceHitCount))`.
  - Herhangi bir parça shredder kesim aşamasına geçtiğinde, Rocket bir parçayı tahta dışına çıkarıp yok ettiğinde, Hammer kilitsiz bir parçanın son modülünü kırdığında veya bir parça `removalHeight` altına düşüp kaldırıldığında `DestroyedPieceCount` `1` artar ve tahtadaki tüm buzların sayacı `1` düşer. (Hammer'ın tek hücre kırması veya buza 1 vurması `DestroyedPieceCount`'ı artırmaz!)
  - `frozenMoveCount` > 0 olan bir parçada `Bomb`, `Key`, `Lock`, `Scissor`, `Rope` varsa buz çözülene kadar bu modifier görselleri gizlenir (`RefreshFreezeState`).
  - Sayaç `0` olduğunda buz çözülür, parça `WakeUpGravity` ile anında yerçekimi/harita çıkışı çözümüne katılır.

### 6.3 Bomba Blok (`PieceSpecialBlockType.Bomb`)
- **Dayanak:** `Assets/Scripts/PuzzlePiece.cs` (`ConfigureBomb`, `TickBombTimer`, `DefuseBomb`, `ReportDestroyed`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.UpdateBombTimers`, `NotifyPieceDestroyed`), `Assets/Scripts/Config/BombExplosionConfig.cs`.
- **Kurallar:**
  - Süre `bombTimerSeconds` en az `1f` saniyeye sabitlenir.
  - Geri sayım yalnızca `PrototypeBoard.StartTimer()` çağrıldıktan sonra başlar (`IsTimerStarted`).
  - Şu durumlarda bomba geri sayımı **duraklar** (`UpdateBombTimers`): `IsTimerPaused` (FreezeTimer booster, Retry/Continue penceresi, ilk-kullanım tutorial kilidi), `IsFrozen` (buzlu), `IsPieceInBoxOrElevator` (kapalı/kısmen açık kutudan henüz tamamen çıkmamış içerik veya kapı animasyonu süren `Unlocking` asansör içi). Defuse edilmiş bomba ile `IsShredderInteractionLocked` olan bomba (`HandoffToPhysics`, `OpenFreefall`, `Shredding`; yani freefall sırasında da) hiç sayılmaz.
  - **Zorunlu Kural:** Bir bomba **yalnızca** (1) shredder'a girerek veya (2) yerinde Hammer ile etkisiz hale getirilerek (`DefuseBomb()` -> `TryRemoveCellWithHammer` içinde yalnızca bomba rozetini söker, hücreleri silmez) zararsız hale getirilebilir.
  - Bomba geri sayımı `<= 0` olursa `PrototypeBoard.UpdateBombTimers` anında patlama VFX'i ile `FailLevel()` tetikler.
  - Bomba defuse edilmeden ve shredder kesimine girmeden başka bir yolla yok edilirse (ör. Rocket ile fırlatılması veya `removalHeight` altına düşmesi), `PrototypeBoard.NotifyPieceDestroyed` içindeki güvenlik kuralı gereği **seviye anında kaybedilir (`FailLevel()`)**!

### 6.4 Anahtar ve Kilit (`Key` & `Lock`)
- **Dayanak:** `Assets/Scripts/PuzzlePiece.cs` (`ConfigureKeyLock`, `TryReleaseKeyLock`), `Assets/Scripts/Gameplay/Pieces/KeyLockCoordinator.cs` (`NotifyPieceDestroyed`, `NotifyLockCarriedAway`, `TryBreakLockWithHammer`, `HandleKeyArrived`), `Assets/Scripts/Gameplay/Pieces/RuntimePieceFactory.cs` (`ResolveKeyLinkId`), `Docs/Decisions/ADR-006-key-lock-opens-on-key-arrival.md`.
- **Kurallar:**
  - `Lock` parçasının `lockKeyPieceId` alanı `Key` parçasının `pieceId` değerine eşlenir (`RuntimePieceFactory.ResolveKeyLinkId`). `lockKeyPieceId` boşsa yedek bir çözümleme yoktur.
  - `Lock` parçası kilit açık olana kadar `IsMovementLocked = true` durumundadır (sürüklenemez, düşmez, shredder'a girmez, Rocket hedefleyemez).
  - `Key` parçası yok edildiğinde (Shredder veya Rocket; veya Hammer ile bütün olarak kırılırsa) bir uçuş animasyonu (`KeyFlight`) başlatılır; kilit **ancak anahtar hedefe vardığında** (`HandleKeyArrived` -> `TryReleaseKeyLock`) açılır ve hemen `WakeUpGravity()` tetiklenir (ADR-006).
  - **Özel Durumlar:**
    - `Lock` parçası Rocket tarafından taşınırsa (normalde `IsMovementLocked` engeller; ancak `TryBeginRocketHandoff` içinde `NotifyLockCarriedAway` savunma amaçlı vardır): anahtar tüketilmiş sayılır ve anahtar rozeti anahtar parçasından sökülür.
    - `Lock` Hammer ile kırılırsa (`TryBreakLockWithHammer`), hem kilit anında açılır hem de bağlantılı `Key` parçasının anahtar rozeti sökülüp normal bloğa dönüşür.
    - Bir `Box` veya `Elevator` içinden sonradan doğan `Lock` parçasının anahtarı daha önce tüketilmişse (`IsKeyConsumed`), o `Lock` doğrudan kilitsiz olarak spawn olur.

### 6.5 Makas ve İp (`Scissor` & `Rope`)
- **Dayanak:** `Assets/Scripts/PuzzlePiece.cs` (`ConfigureRopeScissor`, `TryCutRope`, `TryReleaseAllRopes`, `IsRopeLocked`), `Assets/Scripts/Gameplay/Pieces/RopeScissorCoordinator.cs`, `Assets/Scripts/Gameplay/Pieces/RuntimePieceFactory.cs` (`BuildRopeScissorSetup`), `Docs/Decisions/ADR-007-rope-block-multi-scissor-lock.md`.
- **Kurallar:**
  - `Rope` parçası `ropeScissorPieceIds` listesinde birden fazla (en fazla 10 adet benzersiz kimlik — fazlası veya tekrarı yok sayılır) `Scissor` kimliğine bağlanabilir.
  - `Rope` üzerindeki **tüm** aktif ipler kesilmeden `IsRopeLocked == true` (`IsMovementLocked = true`) kalır; sürüklenemez, düşemez, shredder'a giremez, Rocket ile vurulamaz.
  - Bağlı her `Scissor` parçası yok edildiğinde (Shredder veya Rocket) ipe doğru makas uçuşu başlar ve varışta (`HandleScissorArrived` -> `TryCutRope`) yalnızca ilgili ip kesilir. Tüm ipler sıfırlanınca `Rope` çözülür ve `WakeUpGravity()` çağrılır.
  - `Rope` parçasına Hammer ile vurulduğunda (`TryBreakRopeWithHammer`), bekleyen **tüm** ipler tek vuruşta kesilir ve yalnızca bu `Rope`'a bağlı makasların rozetleri temizlenir.
  - Bir kutu/asansör içinden sonradan doğan `Rope` için bazı makaslar önceden tüketilmişse, kalan kesilmemiş makas sayısına göre başlatılır; tümü tüketilmişse kilitsiz doğar.

### 6.6 Birleşik Bloklar (`Joints` / Combined Blocks)
- **Dayanak:** `Assets/Scripts/Core/Grid/PieceJointGraph.cs`, `Assets/Scripts/PrototypeBootstrap.cs` (`ConfigurePieceJoints`, `RegisterRevealBatchJoints`, `BreakJointsForPiece`), `Docs/Decisions/ADR-009-combined-block-member-leaves-alone.md`.
- **Kurallar:**
  - Parçalar arasında tanımlanan `PieceJointDefinition` bağları `PieceJointGraph` üzerinde yönsüz bileşenler (connected components) oluşturur.
  - Aynı bileşendeki tüm parçalar tek bir rijit grup gibi sürüklenir, kanonik snap arar ve birlikte yerçekimine tabi olur.
  - Grubun herhangi bir üyesi kilitliyse (`Ice`, `Lock`, `Rope`) ya da sürüklemeye/yerçekimine kapalıysa (`RevealArea`) **tüm grup** hareket edemez/düşemez.
  - Bir üye shredder'a girerken (`OpenFreefall`'a geçtiği anda) yalnızca onun bağları kopar; diğer üyeler tahtada kalır.
  - Rocket birleşik bir üyeyi kaldırırsa, kalkış anında sadece fırlatılan üyenin bağları koparılır (`RocketBooster.BreakTargetJointsForLaunch` → `PrototypeBoard.BreakJointsForPiece`); kalan grup üyeleri ayrı veya daha küçük grup olarak tahtada kalır.
  - Hammer tek hücre kırdığında yalnızca vurulan tam `subdivisions x subdivisions` modülüyle kesişen bağlar kırılır (`CollectJointIdsAtPieceCell`) ve bölünme olursa kalan bağ uçları uygun yeni fragment'a yeniden bağlanır (`RemapHammeredJointEndpoints`).

### 6.7 Kutu / Tünel (`RevealAreaKind.Box`)
- **Dayanak:** `Assets/Scripts/Gameplay/Reveal/RevealAreaCoordinator.cs`, `Assets/Scripts/Gameplay/Reveal/RevealAreaDefinition.cs`, `Assets/Scripts/Presentation/Views/BoxRevealAreaView.cs`, `Docs/Decisions/ADR-003-partial-box-content-activation.md`.
- **Kurallar:**
  - `Box`, içinde tahta yerleşimi başında kilitli duran parçalar saklar ve `targetShredCount` kadar sayaç gerektirir (`targetShredCount <= 0` ise açılışta hemen açılır).
  - Sayacı `1` düşüren olaylar: bir parçanın shredder kesimine girmesi (`NotifyPieceShredded`), Hammer'ın bir parçanın son modülünü kırarak onu tamamen yok etmesi (`NotifyPieceHammerDestroyed`) veya doğrudan kutu alanına Hammer vurulması (`TryApplyHammerHitToBox`). Rocket ile yok etme veya `removalHeight` altına düşme kutu sayacını **düşürmez**. *(Rocket ile doğrudan kutuya tıklanırsa `TryLiftBoxWithRocket` kutuyu sayacı beklemeden tek seferde kaldırır ve içeriği anında serbest bırakır!)*
  - **Engelleme Kuralı (`CanMovePiece`):** Kapalı (`Locked`) veya kısmen açılmış (`PartiallyRevealed`) bir kutunun alanına dışarıdan hiçbir parça giremez; oyun başında kutuya tam sığmayan parçalar reveal içeriği sayılmaz (`IsPieceFullyInsideRevealArea`).
  - **Kısmi Açılma (`PartiallyRevealed` & `BoxRevealAreaView` — ADR-003):** Her sayaç düşüşünde kutu kapağı `subdivisions` satır adımlarına kuantize edilerek kısmen açılır. Alt kenardan yukarı doğru **tüm hücreleri açılmış** olan içerik parçaları (veya içindeki birleşik grubun tamamı açılmışsa tüm grup) `Placed` duruma aktive olur.
  - Kutu içinde aktive olan parça, kutunun en alt/iç engel durumuna göre: altında `Blocked` engel yoksa `CanBeginInteraction == false` olduğundan **sürüklenemez**, sadece kutu dışına doğru yerçekimi ile kayabilir (`CanParticipateInGravity == true`). Bir engel (`Blocked`) üstünde duruyorsa kutu içinde de sürüklenebilir (`RevealAreaCoordinator.CanBeginInteraction:430-435`).
  - Kutu alanını tamamen terk eden parça (`Exited`) bir daha kutu içine geri sokulamaz; kutu içindeki parçalar dışarı çıkana kadar Rocket/Hammer hedefi olamaz (`CanUseTargetedBooster == false`).
  - Kutu sayaç hedefi sıfırlanınca `Unlocked` olur; kalan tüm içerik açılır ve görsel kutu sahneden kalkar.

### 6.8 Asansör (`RevealAreaKind.Elevator`)
- **Dayanak:** `Assets/Scripts/Gameplay/Reveal/RevealAreaCoordinator.cs` (`RefreshElevatorOccupancy`, `CanMovePiece`, `IsPieceInElevator`), `Assets/Scripts/Presentation/Views/ElevatorRevealAreaView.cs`.
- **Kurallar:**
  - Asansör `Locked` durumunda başlar: içeriği tahtada henüz yoktur (spawn edilmemiştir).
  - **Durum akışı:** `Locked` → (alan boşalınca) `Unlocking`: içerik bu anda `Placed` olarak spawn edilir ve kapı animasyonu başlar → (kapı animasyonu bitince) `Unlocked`. Level tamamlanması `Unlocked` durumunu, yani kapı animasyonunun bitmesini bekler (`HasPendingRevealContent`).
  - **Açılma Koşulu (`RefreshElevatorOccupancy`):** Asansörün `bounds` dikdörtgeni içinde (1) tahtada `Despawned` olmayan **hiçbir** parça kalmadığında ve (2) asansörle kesişen aktif/açılmamış başka bir kapalı `Box` içeriği bulunmadığında asansör `Unlocking` durumuna geçer, kendi içindeki tüm parçaları aynı anda `Placed` olarak spawn eder ve kapıları açılır.
  - Asansör henüz `Unlocking` iken tahtadaki diğer parçalar onun alanına sürüklenemez (`CanMovePiece`).
  - Asansör içindeki parçaların bomba sayaçları kapı animasyonu (`Unlocking`) bitene kadar durur (`IsPieceInBoxOrElevator` → `IsPieceInElevator`).
  - **Önemli Not / BELİRSİZ:** `RevealAreaCoordinator.CanBeginInteraction`, kutu içeriğinin aksine asansör açıldıktan sonra içeride kalan parçaları kilitlemez (açılınca normal sürüklenebilir); asansör `Locked` halindeyken ise içindeki parçalar henüz board üzerinde spawn edilmemiş olduğu için etkileşim almaz.

### 6.9 Donmuş Shredder (`FrozenShredderSectionDefinition`)
- **Dayanak:** `Assets/Scripts/Gameplay/Shredder/FrozenShredderCoordinator.cs`, `Assets/Scripts/Gameplay/Shredder/FrozenShredderLevelValidation.cs`, `Assets/Scripts/Gameplay/Shredder/ShredderCatchZone.cs` (`TryEvaluateMapExitMember`), `Docs/Decisions/ADR-007-frozen-shredder-sections.md`.
- **Kurallar:**
  - `startColumn` ve `columnCount` (en az 1) ile belirli coarse sütunları `requiredPieceCount` (en az 1, varsayılan 3) sayaç boyunca dondurur.
  - Parçanın herhangi bir hücresi `Y = 0` çıkışında donmuş sütuna değiyorsa parçanın shredder'a girişi engellenir (`TryEvaluateMapExitMember`). (Parça yatay kaydırılarak tamamen donmamış sütunlara getirilebiliyorsa oradan çıkabilir.)
  - `RemainingCount` şu iki yolla `1` düşer: (1) herhangi bir parçanın yok edilmesi (`NotifyPieceDestroyed`), (2) oyuncunun doğrudan donmuş shredder bölümüne Hammer vurması (`HammerBooster.TryStartHammerFrozenShredderImpact` → `ApplyHammerFrozenShredderHit` → `PrototypeBoard.TryApplyHammerHitToFrozenShredder` → `FrozenShredderCoordinator.TryApplyHammerHit`).
  - Aynı levelde çakışmayan birden fazla `FrozenShredderSectionDefinition` tanımlanabilir.

### 6.10 Booster'lar ve Ekonomi / Tutorial Kuralları
- **Dayanak:** `Assets/Scripts/HammerBooster.cs`, `Assets/Scripts/RocketBooster.cs`, `Assets/Scripts/FreezeTimerBooster.cs`, `Assets/Scripts/TimerBooster.cs`, `Assets/Scripts/BoosterButton.cs`, `Assets/Scripts/Gameplay/Input/BoardTargetResolver.cs`, `Assets/Scripts/Config/BoosterEconomyConfig.cs`, `Assets/Scripts/Infrastructure/Services/BoosterInventoryService.cs`, `Assets/Scripts/Gameplay/Tutorial/BoosterFirstUseTutorialCoordinator.cs`.
- **Kilit Açma ve Envanter (`BoosterEconomyConfig` & `BoosterInventoryService`):**
  - Varsayılan kilit açma seviyeleri (`BoosterEconomyConfig`): `FreezeTimer` = **Seviye 4**, `Hammer` = **Seviye 6**, `Rocket` = **Seviye 10**.
  - Editördeki level önizlemesi (`#if UNITY_EDITOR` + `GravityLevelRuntime.IsEditorLevelPreview`) dışında booster adedi `GravityLevelDefinition` içindeki `rocketBoosterCount`/`hammerBoosterCount`/`timerBoosterCount` alanlarından değil kalıcı `BoosterInventoryService` (`PlayerPrefs`) üzerinden okunur (`BoosterButton.ConfigureLevelUseCount`).
  - Booster aktivasyonu geçerli bir ilk hamle sayılır ve henüz başlamamışsa `PrototypeBoard.StartTimer()` çağrılır.
  - İlk kullanım tutorial'ı aktifken (`BoosterFirstUseTutorialRuntime.Gate`) kutu ve donmuş shredder hedeflemeleri kilitlenir; yalnızca hedeflenen parça kabul edilir.
- **Hedef Çözümleme Önceliği (`HammerBooster.ProcessTargetPosition` / `RocketBooster`; parça çözümü `BoardTargetResolver.TryResolve`):**
  1. Tahtadaki dokunulan parça (`TryResolve`)
  2. (Hammer & Rocket) Kapalı/kısmi `Box` (`TryResolveBox`)
  3. (Yalnızca Hammer) Aktif `FrozenShredder` (`TryResolveFrozenShredder`)
- **Hammer (`HammerBooster`):**
  - **Kilitli Parça (`IsMovementLocked`):**
    1. `Ice` ise buza `1` vurur (`TryChipIceWithHammer`). Vuruş burada biter: buz bu vuruşla çözülse bile aynı vuruş Lock/Rope/Bomb'a geçmez.
    2. `Lock` ise kilidi ve `Key` bağını anında kırar (`TryBreakLockWithHammer`).
    3. `Rope` ise tüm ipleri tek vuruşta keser ve bu `Rope`'a bağlı makasların rozetlerini siler (`TryBreakRopeWithHammer`).
    - *Not:* Kilit açılmadığı sürece hücre eksiltmez; yalnızca kilit katmanını söker.
  - **Kilitsiz Parça (`ApplyHammerCellRemoval` -> `PuzzlePiece.TryRemoveCellWithHammer`):**
    1. Üzerinde defuse edilmemiş `Bomb` varsa yalnızca bombayı etkisiz hale getirir (`DefuseBomb()`), hücre silmez ve footprint'i korur!
    2. Aksi halde tıklanan coarse (`subdivisions x subdivisions`) modülü söker. Parçada kalan modül kalmazsa parçayı tamamen yok eder (`ReportDestroyed` -> `DestroyedPieceCount` artar, `Key`/`Scissor`/`Box`/`FrozenShredder` güncellenir).
    3. Tek modül silindiğinde kalan hücreler 4-yönlü bağlı bileşenlere (`FindConnectedComponents`) ayrılırsa `SplitDisconnectedCells` ile en büyük bileşen ana parçada kalır (`Key`/`Scissor`/`IsBombDefused` durumu ana parçada korunur), diğer bileşenler yeni normal `PuzzlePiece` fragment'ları olarak üretilir (kalan fragment'lar bomba/anahtar/makas taşımaz).
  - **Box Üzerinde:** Kutunun kalan sayacını `1` azaltır (`TryApplyHammerHitToBox`).
  - **Frozen Shredder Üzerinde:** O bölümün donma sayacını `1` azaltır (`TryApplyHammerHit`).
- **Rocket (`RocketBooster`):**
  - **Reddedilen Hedefler:** `IsMovementLocked` (`Ice`, `Lock`, `Rope`), zaten serbest düşüşte/shredding'de olanlar ve kutudan henüz tamamen çıkmamış Box içeriği kabul edilmez (`CanUseTargetedBooster`). Spawn edilmiş asansör içeriği hedeflenebilir.
  - **Parça Üzerinde:** Hedef parçanın tüm birleşik bağları kalkışta kırılır (`RocketBooster.BreakTargetJointsForLaunch`), parça yukarı fırlatılır ve `ReportDestroyed` ile yok edilir. (**Dikkat:** Defuse edilmemiş bomba Rocket ile kaldırılırsa level kaybedilir!)
  - **Box Üzerinde (`TryLiftBoxWithRocket`):** Kutu kapağını sayacı beklemeden tek seferde kaldırır ve içindeki tüm parçaları anında serbest bırakır.
- **Freeze Timer (`TimerBooster` & `FreezeTimerBooster`):**
  - `freezeDuration` (varsayılan `10f` saniye, gerçek zamanlı `Time.unscaledDeltaTime`) boyunca hem level zamanlayıcısını hem de tüm bomba sayaçlarını (`PrototypeBoard.IsTimerPaused`) dondurur. Üst üste veya kalan sürede ek kullanım davranışı `FreezeTimerBooster.ActivateFreezeFromPresentation` tarafından yönetilir.

---

## 7. Kazanma ve Kaybetme Koşulları

### 7.1 Kazanma (`LevelComplete`)
- **Dayanak:** `Assets/Scripts/Core/Simulation/BoardOutcomeResolver.cs` (`Evaluate`, `IsFinalRemainingPiece`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.EvaluateBoardOutcome`, `CompleteLevel`), `Assets/Scripts/Gameplay/Reveal/RevealAreaCoordinator.cs` (`HasPendingRevealContent`), `Assets/Scripts/LevelProgressManager.cs`.
- **Kurallar:**
  - `GameState == Ready` veya `Playing` iken saf C# çekirdek (`BoardOutcomeResolver.Evaluate`):
    1. Oynanabilir durumda (`Spawned`, `Placed`, `Dragging`, `Falling`, `HandoffToPhysics`) hiç parça kalmamış ve bekleyen reveal içeriği yoksa (`!HasPendingRevealContent`) **mantıksal kazanma** kilitlenir (`LogicallyWonPendingPresentation`, `PrototypeBoard.logicalWinLocked = true`). Süre sayacı durur ve tahta dışı görsel düşüş/kesim sırasında süre dolsa dahi kaybedilmez.
    2. `BoardSnapshot.Pieces` içindeki **tüm** parçalar `PieceState.Despawned` durumuna ulaştığında ve bekleyen reveal içeriği kalmadığında (`Completed`) `PrototypeBoard.CompleteLevel()` ile `GameState.LevelComplete` tetiklenir.
  - `LevelProgressManager` görsel ilerleme çubuğunu ve uçan voxel'leri yönetir; kazanma kararını belirleyen otorite `BoardOutcomeResolver` + `PrototypeBoard`'dur (progress bar sadece kazanma paneli gecikmesinde görsel tamamlanma rolü oynar).

### 7.2 Kaybetme (`FailLevel` / `Result`)
- **Dayanak:** `Assets/Scripts/Core/Simulation/BoardOutcomeResolver.cs` (`Evaluate`, `CanResumeAfterTimerExpiry`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.EvaluateBoardOutcome`, `UpdateBombTimers`, `NotifyPieceDestroyed`, `FailLevel`, `TryResumeAfterTimerExpiry`), `Assets/Scripts/LevelTimerUI.cs` (`ShowKeepOnPlayingPopup`, `continueTimeStages`, `continueCoinCosts`, `GetContinueSecondsForStage`, `GetContinueCoinCostForStage`).
- **Üç Bağımsız Kaybetme Yolu:**
  1. **Süre Bitimi (`TimeLimit > 0 && TimeRemaining <= 0`):**
     - **Mantıksal Kazanma & Final-Piece Grace:** Çekirdek `IsLogicallyWon == true` ise (tüm parçalar shredder/Rocket/Hammer ile temizlenmişse) veya `TryLockFinalShredderOutcome` ile kilitlenmişse (`finalShredderOutcomeLocked == true`, `ShredderConfig.finalPieceTimerGraceSeconds` **1.8** sn) süre sıfırlansa dahi oyuncu kaybetmez.
     - **Settled Kontrolü (`allSettled`):** Süre sıfıra indiğinde yukarıdaki kilitler yoksa tüm aktif parçaların fiziksel olarak durması (`ArePhysicsBodiesSettled`: `Body.velocity.sqrMagnitude <= 0.01f && Mathf.Abs(Body.angularVelocity) <= 1f`) beklenir; sonra `BoardOutcomeResolver.Evaluate` → `BoardFailureReason.TimeExpired` ile `FailLevel(wasTimerExpiry: true)` tetiklenir.
     - **Continue / Revive (`LevelTimerUI` & `TryResumeAfterTimerExpiry`):** Kurallar `BoardOutcomeResolver.CanResumeAfterTimerExpiry` ile doğrulanır; coin ile aşamalı ek süreler veya reklam izleme ile devam edilebilir. *(Not: `TryResumeAfterTimerExpiry` yorumunda "only one recovery per level" yazsa da sayaç yalnızca fiyat aşamasını seçer.)*
  2. **Bomba Patlaması:** Herhangi bir aktif bombanın süresi `<= 0` olduğunda `BoardOutcomeResolver.Evaluate(..., bombExpired: true)` → `BoardFailureReason.BombExpired` ile anında `FailLevel()` (`WasTimerExpiryFailure = false`).
  3. **Bombanın Shredder Dışında Yok Edilmesi veya Tahta Altına Düşmesi:**
     - Defuse edilmemiş bomba shredder dışında imha edilirse (Rocket vb.) `BoardOutcomeResolver.Evaluate(..., undefusedBombRemoved: true)` → `BoardFailureReason.UndefusedBombRemoved` ile `NotifyPieceDestroyed` içinde anında `FailLevel()` tetiklenir.
     - `PrototypeBoard.Update` içinde herhangi bir parça `transform.position.y < removalHeight` altına düşerse (shredder kilitli parçalar hariç) `ReportDestroyed()` + `ReleaseInstance()` ile kaldırılır; defuse edilmemiş bomba ise yine aynı kuraldan `FailLevel()` tetikler.

---

## 8. Mekaniklerin Birbiriyle Etkileşimi

| Mekanik Çifti | Gerçekleşen Davranış | Dayanak (Dosya / Metot) |
|---|---|---|
| **Buzlu Blok (`Ice`) + Shredder** | Buzlu parça shredder ağzında (`Y = 0`) dursa bile `IsMovementLocked == true` olduğu için `MapExitResolver` / `CanAdmitToMapExit` tarafından içeri alınmaz; buz çözülene kadar ağızda bekler. Buz `0` olduğu anda otomatik yakalanıp kesilir. | `MapExitResolver`, `PrototypeBoard.CanAdmitToMapExit`, `PuzzlePiece.RefreshFreezeState` |
| **Buzlu Blok + Bomba / Key / Lock / Rope / Scissor** | Parça üzerinde hem buz hem başka özel tip varsa buz çözülene kadar kilitli kalır; bomba geri sayımı buz çözülene kadar **duraklar**, diğer özel rozetler gizlenir. Buz çözülünce bomba sayacı akar ve özel tip görünür/aktif olur. | `PuzzlePiece.UsesIceCountdown`, `PuzzlePiece.RefreshFreezeState`, `PrototypeBoard.UpdateBombTimers` |
| **Buzlu Blok + Hammer** | Tek vuruşta buzu `1` düşürür; parça hala buzluysa hücre silmez ve bomba/lock/rope kırmaz. Ancak `DestroyedPieceCount` artmadığı için diğer buzların sayacını düşürmez. | `HammerBooster.ApplyHammerWholePieceHit`, `PuzzlePiece.TryChipIceWithHammer` |
| **Buzlu Blok + Rocket** | Hedef alınamaz (`IsMovementLocked`). | `RocketBooster.TryStartRocketImpact` |
| **Bomba + Shredder** | Güvenli imha yoludur. Parça `cutterSeamY` kesimine girip feed başladığında `IsBeingShredded` (hesaplanan özellik: feed modunda `true`) olur ve bomba zararsız sayılır. Bomba sayacı zaten `HandoffToPhysics` anından itibaren durur. | `PuzzlePiece.ReportDestroyed`, `PuzzlePiece.TryBeginOffBoardFreefallShredding` |
| **Bomba + Hammer** | İlk vuruş bombayı yerinde **defuse** eder (`DefuseBomb()`); hücre silinmez. İkinci vuruş normal parça gibi hücre kırabilir. | `PuzzlePiece.TryRemoveCellWithHammer` |
| **Bomba + Rocket** | Defuse edilmemiş bombayı Rocket ile kaldırmak **anında Level Kaybettirir (`FailLevel()`)**. Önce Hammer ile defuse edilmişse Rocket güvenle kaldırabilir. | `PrototypeBoard.NotifyPieceDestroyed`, `RocketBooster` |
| **Bomba + FreezeTimer** | FreezeTimer aktifken `IsTimerPaused == true` olduğu için hem level süresi hem tahtadaki tüm bombalar duraklar. | `PrototypeBoard.UpdateBombTimers`, `FreezeTimerBooster` |
| **Bomba + Box / Elevator** | Kutudan henüz **tamamen** çıkmamış (`HasLeftBox`) içerikteki bombanın sayacı kutu `Unlocked` olana kadar durur; kısmen çıkmak yetmez. Asansörde ise yalnızca kapı animasyonu (`Unlocking`) sırasında durur; `Locked` asansörün içeriği henüz tahtada yoktur. | `PrototypeBoard.UpdateBombTimers`, `RevealAreaCoordinator.IsPieceInBoxOrElevator` |
| **Combined (Joint) + Shredder** | Shredder'a değen üye önce `OpenFreefall`'a geçer; bağı o anda kopar, yay görseli kesici hizasında kopar; ortaklar arkasından iner. Ortaklardan biri takılıysa hiçbir üye çıkmaz (ADR-012). | `MapExitResolver.CanPartnersFollow`, `BoardSimulationResolver.TryCommitMapExit`, `PrototypeBoard.OnBeforePieceExitMap` |
| **Combined (Joint) + Tek Kilitli Ortak** | Grubun tek bir üyesi `Ice`, `Lock` veya `Rope` ile kilitliyse (ya da kapalı Box içindeyse) **bütün grup** sürüklenemez ve düşemez. | `PrototypeBoard.CanBeginPieceInteraction`, `PrototypeBoard.CanPieceParticipateInGravity` |
| **Combined (Joint) + Hammer / Rocket** | Hammer yalnızca kırılan hücreye bağlı joint'i koparır; Rocket fırlattığı parçanın joint'lerini kalkışta koparır. | `PrototypeBoard.RemapHammeredJointEndpoints`, `RocketBooster.BreakTargetJointsForLaunch` → `PrototypeBoard.BreakJointsForPiece` |
| **Combined (Joint) + Box** | Kutu içindeki birleşik grup, kısmi açılmada grubun **tüm üyeleri** tamamen açığa çıkana kadar aktive edilmez; açılınca grup olarak serbest kalır. | `RevealAreaCoordinator`, ADR-003 |
| **Key/Lock + Hammer** | `Lock` üzerine Hammer vurulursa kilit anında açılır ve tahtadaki `Key` rozeti de kaldırılır (`Key` normal bloğa döner). | `HammerBooster.ApplyHammerWholePieceHit`, `KeyLockCoordinator.TryBreakLockWithHammer` |
| **Scissor/Rope + Hammer** | `Rope` üzerine Hammer vurulursa kaç makas kaldığına bakılmaksızın **tüm** ipler tek vuruşta kesilir ve bu `Rope`'a bağlı makasların rozetleri temizlenir. | `HammerBooster.ApplyHammerWholePieceHit`, `RopeScissorCoordinator.TryBreakRopeWithHammer` |
| **Key/Scissor + Rocket** | Kilitsiz `Key` veya `Scissor` Rocket ile yok edilebilir; uçuş animasyonu başlar ve varışta kilidi açar / ilgili ipi keser. (`Lock` ve `Rope` ise kilitliyken Rocket hedefi olamaz.) | `PuzzlePiece.TryBeginRocketHandoff`, `KeyLockCoordinator`, `RopeScissorCoordinator` |
| **Key/Scissor + Hammer Split** | Hammer bir `Key` veya `Scissor` parçasını ikiye bölerse, `SplitDisconnectedCells` en büyük bileşeni ana parçada bırakır (`Key`/`Scissor` kimliği onda kalır), küçük kopan parça normal bloğa dönüşür. | `PuzzlePiece.SplitDisconnectedCells` |
| **Box + Elevator Kesişimi** | Asansör alanında açılmamış/kısmi Box içeriği varsa, tahtadaki diğer parçalar temizlense bile Box içeriği boşalana kadar asansör kapısını açmaz. | `RevealAreaCoordinator.RefreshElevatorOccupancy` |
| **Box + Hammer / Rocket** | Kutu kapağına vurulan Hammer sayacı `1` düşürür. Kutu kapağına vurulan Rocket sayacı görmezden gelip **kutuyu tamamen kaldırarak** içindeki tüm parçaları anında serbest bırakır. | `BoardTargetResolver`, `RevealAreaCoordinator.TryApplyHammerHitToBox`, `TryLiftBoxWithRocket` |
| **Frozen Shredder + Hammer / Combined** | Donmuş shredder şeridi kendi sütunundan çıkacak tekil veya birleşik parçaları kilitler; parça donmamış başka sütunlara sığıyorsa çıkabilir. Hammer doğrudan donmuş şeride vurularak sayacı `1` düşürebilir. | `ShredderCatchZone.TryEvaluateMapExitMember`, `FrozenShredderCoordinator.TryApplyHammerHit` |
| **Shredder Altındaki Parça + Üstteki Parçanın Yerçekimi** | Altında shredder'a akmakta olan (`Reserved` / `OpenFreefall`) parça varken üstteki parça kanonik Y satırına takılıp durmaz; alttaki parçayı fine-cell hassasiyetle takip ederek `Y = 0` çıkışına kadar iner. | `PrototypeBoard.HasTransitiveShredderSupportBelow` |

---

## 9. BELİRSİZ Noktalar ve Geliştiriciye Sorular

1. **Pinler (`PinDefinition`):**
   - `PinDefinition` grid üzerinde engel yaratmıyor ve yalnızca `CircleCollider2D` üretiyor; normal grid parçalarının collider'ları devre dışı olduğu için pinler şu an oyunda **işlevsiz** görünüyor. Pinler tamamen kaldırılacak legacy kalıntı mı, yoksa ileride kullanılacak mı?
2. **`PieceCellType.Hook` Hücrelerinin Amacı:**
   - `LevelBoardSnapshotBuilder.HasBlockCells` en az bir `Block` arıyor ancak `CreatePieceModel` `Hook` hücrelerini de `LocalCells` içine katarak grid rezervasyonuna dahil ediyor. `Hook` hücrelerinin görsel/oynanış açısından özel bir rolü var mı?
3. **`exitWidth` vs. `ShredderWheelLayout` ve `shredderCount`:**
   - `exitWidth` yalnızca alt çerçeve ve duvar collider boşluğunu ayarlıyor, `shredderCount` / `shredders` dizisi ise `ShredderWheelLayout.Compute` içinde kullanılmıyor (tüm `boardColumns` her zaman tekerlekle kaplanıyor). Daraltılmış alt çıkış (shredder'ın sadece ortadaki N sütunu kapsaması) level tasarımında desteklenmeli mi?
4. **Süre Bitimi Sonrası Continue / Revive Sınırı:**
   - `PrototypeBoard.TryResumeAfterTimerExpiry` yorumunda *"only one recovery per level"* yazıyor ancak kodda sınır yok ve `LevelTimerUI` 4 aşamalı fiyat (`[900, 1900, 2900, 3900]`) tanımlıyor. Tasarımda sınırsız revive mı hedefleniyor yoksa maksimum revive sayısı olacak mı?
5. **Hammer ile Bomba Defuse + Split Etkileşimi:**
   - Hammer bombaya ilk vuruşta bombayı tamamen temizliyor (ikinci vuruşta parça normal gibi kırılabiliyor). Bu çift adımlı davranış kasıtlı tasarım mı, yoksa defuse aynı vuruşta hücreyi de silmeli mi?
6. **Buzlu Özel Bloklar (`frozenMoveCount > 0` + `Bomb`/`Lock`/`Rope`):**
   - `PuzzlePiece.UsesIceCountdown` yalnızca `PieceSpecialBlockType.Ice` için değil, `frozenMoveCount > 0` olan herhangi bir özel blok tipi için de çalışıyor ve buz çözülene kadar bomba/kilit görselini saklıyor. Karma (ör. hem buzlu hem bombalı) bloklar resmi level tasarım kuralı mıdır?
7. **`BoosterButton` Seviye Bazlı Başlangıç Adetleri (`rocketBoosterCount` vb.):**
   - `GravityLevelDefinition` üzerindeki booster adet alanları yalnızca editör önizlemesinde kullanılıyor; gerçek oyunda `BoosterInventoryService` (`PlayerPrefs`) geçerli. Level başında ücretsiz/sabit booster veren özel bölümler olacak mı?
8. **Elevator Açıldıktan Sonra İçerik Etkileşimi:**
   - Box açılırken içindeki parçalar engele değmedikçe sürüklenemiyor; ancak Elevator açıldığında içindeki parçalar normal parça gibi doğrudan sürüklenebiliyor. Asansörden çıkan parçalar için de sürükleme kısıtı gerekiyor mu?
9. **Booster Hedefinde Tıklanabilirlik ve İlk-Kullanım Tutorial Kısıtları:**
   - `BoosterFirstUseTutorialCoordinator` aktifken kutu ve donmuş shredder'a Hammer/Rocket atılması engelleniyor. Bu kural yalnızca tutorial adımları için mi geçerli kalmalı?

---

## 10. Oyun Mantığının `MonoBehaviour` ve Unity Fiziğine Bağlı Kısımları

Aşağıdaki özet, hangi kuralların saf C# içinde yaşayabildiğini, hangilerinin doğrudan `MonoBehaviour` yaşam döngüsüne (`Update`, `FixedUpdate`, `Coroutine`, Sahne Objeleri) veya Unity `Physics2D` motoruna bağımlı olduğunu ayırır:

### 10.1 Saf C# / Unity Fiziğinden Bağımsız Mantık Katmanı
- **Grid Doluluk & Hareket Doğrulaması:** `Assets/Scripts/Core/Grid/GravityBoardGrid.cs`, `FineGridDragStepper.cs`, `GridReleaseSnapPlanner.cs`, `GravityLevelGridCoordinates.cs`, `LevelBoardSnapshotBuilder.cs`
- **Oyun & Parça Durum Makineleri:** `Assets/Scripts/Core/StateMachine/StateMachine.cs`, `Assets/Scripts/Gameplay/Pieces/PieceModel.cs`
- **Birleşik Grup Çizgesi:** `Assets/Scripts/Core/Grid/PieceJointGraph.cs`
- **Sürükleme, Bırakma, Yerçekimi, Harita Çıkışı & Sonuç Çözümü:** `Assets/Scripts/Core/Simulation/BoardSimulationResolver.cs`, `GravityResolver.cs`, `MapExitResolver.cs`, `MapExitEvent.cs`, `BoardOutcomeResolver.cs`, `DragSessionState.cs`, `DragMoveResolver.cs`, `ReleaseSnapResolver.cs`, `IBoardRuleQueries.cs` (saflık `Tests/Editor/CorePurityTests` ile korunur).
- **Reveal & Koordinasyon Mantığı (kısmen):** `Assets/Scripts/Gameplay/Reveal/RevealAreaCoordinator.cs` (`CanMovePiece`, `CanBeginInteraction`, `CanParticipateInGravity`, `RefreshElevatorOccupancy`), `KeyLockCoordinator.cs`, `RopeScissorCoordinator.cs`, `FrozenShredderCoordinator.cs` (not: `ShredderCatchZone` bir `MonoBehaviour`'dır, bu katmana girmez)

### 10.2 `MonoBehaviour` / Coroutine / Sahne Döngüsüne Bağlı Oyun Mantığı
- **`PrototypeBootstrap.cs` (`PrototypeBoard`):**
  - `Update()`: Level süre sayacı (`TimeRemaining`), bomba süreleri (`UpdateBombTimers`), tahta altı düşme eşiği (`removalHeight` kontrolü, **`Transform.position.y`** okur!) ve olay/kare bazlı sonuç değerlendirmesi (`EvaluateBoardOutcome` → saf C# `BoardOutcomeResolver.Evaluate`).
  - Çok sayıda alt sistemin sahipliği ve koordinasyonu tek büyük `MonoBehaviour` içinde tutulur.
- **`PuzzleDragController.cs`:**
  - `Update()` ve `FixedUpdate()` içinde pointer girdisini tam sayı `1/65536` fine-hücre tick'ine çevirir (`DragSessionState.FineUnitsToFixedTicks`), olayla tetiklenen simülasyon ve sürükleme çözümünü (`PrototypeBoard.TryApplyDragDeltaFixed`, `TryCommitCanonicalSnapRelease`, `TryRestoreDragEndFallback`, `TryResettlePendingCanonical`, `TryResolveSimulation`) başlatır ve düşüş/yerleştirme görsellerini oynatır. Sürükleme, bırakma, yerçekimi ve harita çıkışı kurallarının kendisi saf C#'tır (`Core/Simulation`).
- **`PuzzlePiece.cs`:**
  - Tüm modifier durumları (`IsFrozen`, `IsBomb`, `IsKeyLocked`, `IsRopeLocked`), bomba sayacı (`TickBombTimer`), `SplitDisconnectedCells` ve Rocket/Shredder handoff korutin/tween akışları `MonoBehaviour` üstünde tutulur (hem model hem görünüm rolü taşır).
- **`BlockShredder.cs`:**
  - `FixedUpdate()` içinde freefall adımlama (`TickFreefallPieces`), besleme ilerleyişi (`TickActiveFeeds`) ve `FeedPieceIntoShredder` korutini; harita çıkışını takip eden görsel serbest düşüş (`BeginCommittedOpenFreefall`) sunar, oyun kuralı vermez.
- **Booster ve UI Tetikleyicileri (`HammerBooster.cs`, `RocketBooster.cs`, `FreezeTimerBooster.cs`, `TimerBooster.cs`, `LevelTimerUI.cs`, `BoosterButton.cs`):**
  - Çoğu booster etkisi görsel `DOTween` veya `Coroutine` tamamlanma callback'ine (`OnComplete`, `ActivateFreezeFromPresentation`) bağlı olarak state tüketir / uygular (`HammerBooster.Update`, `RocketBooster.Update`, `TimerBooster.Update`, `FreezeTimerBooster.Update`).

### 10.3 Unity Fiziği (`Physics2D`, `Rigidbody2D`, `Collider2D`, `Physics2D.SyncTransforms`) Bağımlılıkları
1. **`OpenFreefall` Düşüş Simülasyonu (`BlockShredder.cs`, `PuzzlePiece.cs`):**
   - Parça `OpenFreefall`'a geçtiğinde `PuzzlePiece.ApplyLifecyclePhysicsProfile` → `ApplyOpenFreefallPhysicsProfile` tarafından `Rigidbody2D.simulated = true` (`Dynamic`, `ShredderPhysicsFreefall` katmanı) ve `Collider2D.enabled = true` açılır. Düşüş `Body.velocity` ve `KeepFreefallVertical` (`Body.position.x` & `Body.rotation` sabitleme) ile `FixedUpdate` fizik adımında gerçekleşir (`LimitFreefallDescentAboveObstacles`).
   - `cutterSeamY` kesim çizgisini geçme tespiti collider sınırları / parça konumu ve `PuzzlePiece.TryBeginOffBoardFreefallShredding` üzerinden fizik adımlarında tetiklenir.
2. **Timer Bitiminde Settled Kontrolü (`PrototypeBootstrap.cs` - `PrototypeBoard.Update`):**
   - Süre sıfırlandığında kaybetmeden önce aktif fizik parçalarının durup durmadığını belirlemek için `piece.Body.velocity.sqrMagnitude <= 0.01f && Mathf.Abs(piece.Body.angularVelocity) <= 1f` doğrudan `Rigidbody2D` üzerinden okunur.
3. **Hammer Bölünmesinde Anlık Fizik Senkronizasyonu (`PuzzlePiece.cs` - `SplitDisconnectedCells`):**
   - Kopan parçalar havuzdan üretildikten hemen sonra `Physics2D.SyncTransforms()` çağrılır.
4. **Engel & Harita Çarpışıcıları (`GravityLevelRuntime.cs` - `CreateMapCollisionBlocks`, `CreateObstacles`, `CreatePin`):**
   - Harita duvarları, engeller ve kullanılmayan pinler sahnede `BoxCollider2D` / `CircleCollider2D` oluşturur (`MapExitResolver` bu collider'ları kontrol etmez).
   *(Eski `ShredderPhysicsIsland.cs` ve `BlockShredder.TryStartPhysicsIsland` kalıntıları 3c aşamasında kaldırılmıştır.)*
