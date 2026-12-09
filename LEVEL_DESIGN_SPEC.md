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
  - **Dayanak:** `Assets/Scripts/Core/Grid/LevelBoardSnapshotBuilder.cs` (`MarkObstacles`), `Assets/Scripts/Level/GravityLevelRuntime.cs` (`CreateObstacles`), `Assets/Scripts/Presentation/Views/LevelRuntimeRoot.cs` (`RentObstacleCollision`), `Assets/Scripts/PrototypeBootstrap.cs` (statik `PrototypeBootstrap.RegisterPhysicsIslandGridBlocker`).
  - **Kurallar:** `usesGridCells == true` ise `gridCell` ve `sizeInGridCells` (coarse) `subdivisions` ile çarpılarak fine grid'de `Blocked` işaretlenir. `usesGridCells == false` (legacy) ise `centreCell` etrafında `sizeInFineCells` boyutu kadar `Blocked` işaretlenir. Her iki yolda da `quarterTurns % 2 != 0` ise en-boy yer değiştirir. Her engel için oluşturulan collider `physicsIslandGridBlockerColliders` listesine eklenir; ancak shredder giriş kabulü (`CanAdmitPieceAtMapExit`) bu listeyi kullanmaz.
- **Pinler (`PinDefinition`):**
  - **Dayanak:** `Assets/Scripts/Level/GravityLevelRuntime.cs` (`CreatePin`), `Assets/Scripts/PrototypeBootstrap.cs` (`CreateStaticCircle`).
  - **BELİRSİZ / Ölü Kod Durumu:** `PinDefinition` sahnede üzerinde `CircleCollider2D` olan statik bir daire objesi oluşturur (`CreateStaticCircle`). Pinlerin tek başka etkisi, `GravityLevelDefinition.CountOpenEmptyBottomRows` hesabında içerik sayılmalarıdır (shredder düşme boşluğunu etkiler). `LevelBoardSnapshotBuilder` `level.pins` listesini okumaz ve `GravityBoardGrid` üzerinde `Blocked` işaretlemesi yapmaz; `CreateStaticCircle` da collider'ı `physicsIslandGridBlockerColliders` listesine kaydetmez. Normal grid oyununda parçaların collider'ları kapalı ve `Body.simulated = false` olduğu için pinlerin mevcut grid/yerçekimi/sürükleme kurallarına etkisi **yoktur** (yalnızca legacy fizik prototipinden kalma olma ihtimali vardır — geliştirici sorusu olarak aşağıda listelenmiştir).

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
    4. Üyelerden biri `Placed` veya `Dragging` durumunda değilse. Düşüş animasyonu hâlâ süren `Falling` parça yakalanamaz; animasyonu bitmiş ama hâlâ `Falling` kalmış parça seçimden önce `Placed`'e çevrilir ve yakalanabilir.
  - `CanBeginPieceInteraction` geçen ilk dokunuş `PrototypeBoard.StartTimer()` çağırır (timer başlar, `Playing`'e geçilir). `StartTimer`, `TryBeginPieceDrag`'den önce çağrılır; sürükleme bu adımda reddedilse bile timer başlar. Bu **kasıtlıdır**: geçerli bir parçaya ilk dokunuş hamle sayılır.
  - Sürükleme başlarken grup üyeleri `PieceState.Dragging` durumuna geçer, ancak grid üzerindeki `Occupied` hücreleri **korunur**.

### 3.2 Grid Üzerinde Sürükleme ve Köşe Yuvarlama (Sub-Cell Stepping & Beveling)
- **Dayanak:** `Assets/Scripts/PuzzleDragController.cs` (`FixedUpdate`, `TryMoveSelectedPieceOnGrid`, `TryResolveBlockedAxis`, `WouldSelectionOverlapActiveGridFalls`), `Assets/Scripts/Core/Grid/FineGridDragStepper.cs` (`TryGetTraversalSteps`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.CanMovePiece`).
- **Kurallar:**
  - Hareket fine-cell adım adım (`1` fine hücre) hesaplanır. Çok hücreli diyagonal farklarda `FineGridDragStepper` önce büyük ekseni dener; eşitlikte X eksenine öncelik verir.
  - Birleşik parçalarda (`PieceJointGraph`) tüm grup aynı `(dx, dy)` ötelemesiyle `PrototypeBoard.CanMovePieceGroupBy` → `Grid.CheckGroupPlacementIgnoringMembers` üzerinden kontrol edilir.
  - **Aktif Düşüş Çakışması Engeli (`WouldSelectionOverlapActiveGridFalls`):** Sürüklenen grup, halihazırda animasyonlu düşüş (`PieceState.Falling`) gerçekleştiren başka bir parçanın hedefinden **o anki görsel konumuna** kadar kalan dikey sütun aralığına giremez. Aralık parçanın `transform.position` değerinden hesaplanır ve animasyon ilerledikçe küçülür.
  - **Serbest Düşüş / Shredding Alanı Engeli (`PrototypeBoard.CanMovePiece`):** Tahta dışındaki `OpenFreefall` / `Shredding` parçaların ayak iziyle çakışan hareketlere ve `RevealAreaCoordinator.CanMovePiece` engellerine izin verilmez.
  - **1:1 Köşe Yuvarlama (Beveling / Funneling - `TryResolveBlockedAxis`):** Ana eksen tıkandığında ve parça bir alt hücre sınırını en az `SubCellAxisDeadzone` (`0.02f`) kadar aşmışsa, tek fine hücrelik kaydırmayla diğer eksende yol açılıyorsa sistem parçayı `1` fine hücre yana kaydırarak köşeden geçmesine yardım eder.
  - Tam fine hücre dışında, seçili parça fine hücre biriminde yaklaşık `±0.99996` aralığında görsel alt-hücre kaydırması alabilir (`fineDragRemainder`; sınır adımı başarısız olduğunda sıkıştırılır); ancak **tüm oyun kuralları fine grid koordinatı üzerinden işler**.
  - Bir engele veya kilitli parçaya çarpıp başladığı hücrede kalan sürüklemelerde çekilen mesafe yeterliyse (`PuzzlePiece.IsBlockedDragAttempt`) bırakma anında titreşim geri bildirimi (`PlayRejectShake`) tetiklenir.

### 3.3 Bırakma ve Kanonik Hizalama (Canonical Snap Release)
- **Dayanak:** `Assets/Scripts/PuzzleDragController.cs` (`CommitDragEnd`, `TryCommitCanonicalSnapRelease`, `TryRestoreDragEndFallback`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.CanTraversePieceGroupTo`), `Assets/Scripts/Core/Grid/GridReleaseSnapPlanner.cs` (`IsCanonicalAnchor`, `CollectCanonicalCandidates`).
- **Kurallar:**
  - Parça bırakıldığında (`CommitDragEnd`), yalnızca altındaki grid boşsa değil **kanonik (coarse grid hizalı) koordinata** oturmak zorundadır: `Anchor.X % subdivisions == 0 && Anchor.Y % subdivisions == 0` (`GridReleaseSnapPlanner.IsCanonicalAnchor`).
  - Bırakmada seçili parçanın anchor'ı için kanonik adaylar şu sırayla denenir (`GridReleaseSnapPlanner.CollectCanonicalCandidates`): yuvarlanmış hedef, görsel ve grid anchor'ını çevreleyen köşeler, son kanonik sürükleme noktası, kanonik başlangıç noktası, ardından ±2 coarse hücrelik 5x5 tarama. Birleşik grupta önce tüm üyelerin kanonik kalması şartı aranır, bulunamazsa bu şart olmadan tekrar denenir.
  - Parça grubu yalnızca mevcut konumdan aday konuma engel aşmadan (`CanTraversePieceGroupTo`) ulaşabiliyorsa oraya oturur; duvar/parça arkasından ışınlanamaz.
  - **Fallback Sırası (`TryRestoreDragEndFallback`):** Geçerli hiçbir kanonik aday bulunamazsa sırasıyla (1) son kanonik sürükleme noktası (`lastCanonicalDragAnchor`), (2) sürükleme başlangıç noktası (`selectedPieceStartAnchor`) — ikisi de yalnızca kanonikse ve oraya engelsiz ulaşılabiliyorsa — veya (3) mevcut konum denenir. (3) kanonik olmayabilir; bu durumda yalnızca hata logu basılır. Kanonik snap başarısız olduğunda, geri dönüş başarılı olsun olmasın `PlayRejectShake` oynatılır.
  - **Mid-Drag Shredder Yakalaması:** Sürükleme sırasındaki seçili parça (`selectedPiece` veya aynı `jointGroup` içindeki ortağı), `PuzzleDragController.CapturePiecesAtShredderBoundary` tarafından **bilinçli olarak atlanır** (`KnownIssues.md` ile uyumlu). Parça ancak bırakıldıktan sonra veya seçili değilken alt çıkıştan yakalanır.

---

## 4. Yerçekimi (Gravity) Sistemi

### 4.1 Planlama, Sıralama ve Eşzamanlı Düşüş
- **Dayanak:** `Assets/Scripts/PuzzleDragController.cs` (`FixedUpdate`, `AdvanceGridGravityPresentation`, `TryBuildSettledGridGravityPlan`, `TryCommitIndependentGravityGroup`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.TryPlanJointGroupGravityMove`, `TryCommitCoordinatedGravityMove`).
- **Kurallar:**
  - Yerçekimi `WakeUpGravity` ve tahta doluluk değişikliği olaylarıyla anında tetiklenir. Ayrıca aktif bir grid düşüşü yokken `FixedUpdate` her adımda planlamayı yeniden çalıştırır (boştayken pratikte yoklama yapar).
  - `TryBuildSettledGridGravityPlan`, yerçekimine katılabilen yerleşik (`Placed`) tüm parçaları tarar:
    - Grup kontrolü (`IsEligibleJointGravityGroup`): Joint grubundaki **herhangi** bir üye `IsMovementLocked` (`Ice`, `Lock`, `Rope`) ise, `Placed` durumunda değilse (ör. sürüklendiği için `Dragging`) ya da `CanPieceParticipateInGravity` → `RevealAreaCoordinator.CanParticipateInGravity` `false` dönüyorsa (ör. kapalı/kısmen açık kutu içi) tüm grup düşmez.
  - **Öncelik (`TryCommitIndependentGravityGroup`):** Hedef `ToAnchor.Y` değeri en düşük (tahtanın en altına inecek) grup önce seçilir; eşitlikte en küçük parça kimliği kazanır. Tek bir grubun hedefi `PrototypeBoard.TryPlanJointGroupGravityMove` ile hesaplanır.
  - **Eşzamanlı Düşüş:** Desteği kalkan parça, aynı sütunda altında hâlâ düşen bir parça olsa bile beklemeden düşmeye başlar ve hedefi alttakinin hedefinin üstü olur. Görselde alttakine yetişmemesi için başlangıç hızı alttakinin o anki hızıyla sınırlanır (`TryResolveFallStartSpeedCap`). Paylaşılan sütunda üstte düşen bir parça varsa veya bırakma snap animasyonu sürüyorsa (`gravityBatchColumns`) parça yine bekler.

### 4.2 Destek Yığını (Support Stack) Senkronizasyonu
- **Dayanak:** `Assets/Scripts/PuzzleDragController.cs` (`TryExpandGravitySupportStack`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.TryCommitCoordinatedGravityMove`).
- **Kurallar:**
  - Bir alt parça düşerken hemen üstünde oturan ve yalnızca alttaki parça(lar) tarafından desteklenen başka serbest parçalar varsa (`TryExpandGravitySupportStack`), her iki taraf da aynı düşüş mesafesine kadar engel görmüyorsa ve aynı `TweenConfig` parametrelerini kullanıyorsa tek bir atomik işlemde (`TryCommitCoordinatedGravityMove`) birlikte düşerler.
  - Birleşik parça (`Joint`) grupları da geçici destek yığınına katılabilir; aday her zaman tüm grubuyla birlikte eklenir (`CollectJointGroupPieces`).

### 4.3 Kanonik Y Kırpma vs. Shredder Altı Takip
- **Dayanak:** `Assets/Scripts/PuzzleDragController.cs` (`TryTrimSingleFallTargetToCanonicalY`, `RetargetActiveGridFalls`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.TryTrimGroupFallTargetsToCanonicalY`, `PrototypeBoard.HasTransitiveShredderSupportBelow`).
- **Kurallar:**
  - Normal tahta içi düşüşlerde parça/grup hedefi, hedefin üstündeki **yerleşimi geçerli olan ilk** kanonik Y satırına kırpılır ki parçalar coarse grid arasına takılı kalmasın. O satır doluysa daha üstteki kanonik satırlar denenir; hiçbiri uygun değilse parça o adımda düşmez.
  - **İstisna:** Parçanın hemen altında (doğrudan veya zincirleme olarak) shredder'a teslim edilen (`Reserved` / `HandoffToPhysics` / `Shredding` veya off-board `OpenFreefall`) bir parça varsa (`HasTransitiveShredderSupportBelow`), kırpma uygulanmaz; üstteki parça altındaki shredder akışını tam fine-cell hassasiyetle takip ederek `Y = 0` çıkışına kadar inebilir.
  - Altındaki yer açıldığında (alttaki parça daha aşağı düştüğünde veya shredder'a girdiğinde) `RetargetActiveGridFalls`, mevcut `PieceState.Falling` animasyonunu aynı hızla daha aşağı hedefe kesintisiz uzatır.

---

## 5. Shredder Kuralları

### 5.1 Shredder Yerleşimi ve Geometri
- **Dayanak:** `Assets/Scripts/Level/GravityLevelRuntime.cs` (`CreateShredders`, `CreateShredderCatchZone`), `Assets/Scripts/Gameplay/Shredder/ShredderWheelLayout.cs` (`Compute`), `Assets/Scripts/Level/GravityLevelDefinition.cs` (`GravityGridMetrics.EffectiveShredderDropBelowBoard`, `CountOpenEmptyBottomRows`), `Assets/Scripts/Config/ShredderConfig.cs`.
- **Kurallar:**
  - Shredder tekerlekleri, `level.shredderCount` veya `level.shredders` dizisinden bağımsız olarak tüm `boardColumns` genişliğini kaplayacak şekilde birbirine değen tam sıralı tekerlekler olarak dizilir (`ShredderWheelLayout.Compute`).
  - Tekerleklerin merkezi, tahtanın alt kenarının (`BoardBottomY`) `EffectiveShredderDropBelowBoard + WheelRadius` kadar altındadır. `CountOpenEmptyBottomRows`, tahtanın altında hiçbir içerik (parça, pin, pasif hücre) bulunmayan **aktif ve boş** satırları sayar ve düşme boşluğunu bu kadar azaltır; pasif hücreler (`inactiveBoardCells` / `inactiveFineCells`) içerik sayılır ve sayımı durdurur.
  - `GravityLevelDefinition.shredderCount` hiçbir yerde okunmaz (ölü alan). `shredders` dizisi yalnızca level editör penceresi (`GravityLevelEditorWindow`) tarafından okunur; çalışma anında kullanılmaz.

### 5.2 Harita Çıkış Kabulü (Map-Exit Admission / `OpenFreefall`)
- **Dayanak:** `Assets/Scripts/Gameplay/Shredder/ShredderCatchZone.cs` (`ContainsMapExitFootprint`, `TryEvaluateMapExitMember`), `Assets/Scripts/BlockShredder.cs` (`TryCapturePiece`, `TryCaptureJointGroupAtMapExit`, `CanAdmitPieceAtMapExit`), `Assets/Scripts/PuzzleDragController.cs` (`CapturePiecesAtShredderBoundary`; `Update`, `FixedUpdate` ve iniş anında çağrılır, `TryCapturePiece`'in tek çağırıcısıdır).
- **Bir parçanın shredder'a girebilmesi (ve `OpenFreefall`'a geçmesi) için tüm koşullar:**
  1. `GameState` aktif olmalı (`Playing` — veya level son an kontrolü).
  2. Parça durumu `Placed`, `Dragging` veya `Falling` olmalı (`Falling` ise yalnızca en alt hücre kenarı `-boardRows * 0.5f + 0.08f` sınırına indiğinde yakalanır). **Seçili/sürüklenen parça (`selectedPiece` ve ortakları) bırakılana kadar atlanır.**
  3. `IsMovementLocked` (`Ice`, `Lock`, `Rope`) veya `IsShredderInteractionLocked` olmamalı.
  4. Reveal alanı koordinatörü serbest düşüşe izin vermeli (kapalı/kısmi kutu içinde kilitli olmamalı; `CanAdmitPieceAtMapExit` engel collider'larına bakmaz; yalnızca parçanın hücrelerinin tahta dışındaki aktif `OpenFreefall` / kesilmemiş `Shredding` parçalarıyla çakışmadığını doğrular).
  5. **Tüm Alt Dalların Açık Olması (`TryEvaluateMapExitMember`):**
     - Parçanın her alt-uzantısı/kolu kontrol edilir: `Y = 0`'a basmayan bir kolun altındaki sütun `Y = 0`'a kadar tamamen boş (veya aynı parça/grup) olmalı, o sütun shredder şeridinde olmalı ve donmuş olmamalıdır. Kolun altında herhangi bir yükseklikte engel, başka parça veya donmuş bölüm varsa parça shredder'a **giremez** (`IsHangingBranchDropClear`).
     - `cell.Y == 0` noktasındaki sütunlarda o coarse sütundaki `FrozenShredder` bölümü donmuşsa (`PrototypeBoard.IsShredderFineColumnFrozen` → `FrozenShredderCoordinator.IsFineColumnFrozen`) giriş **tamamen engellenir**.
     - En az bir hücresi aktif (donmamış) bir `Y = 0` shredder sütununa basıyor olmalıdır.
- **Birleşik Blok (Combined Block) Çıkış Kuralı (`TryCaptureJointGroupAtMapExit` — ADR-008):**
  - Parça bir `PieceJointGraph` grubunun üyesiyse tek başına çıkamaz.
  - Grubun **her üyesi**, diğer grup üyelerinin işgal ettiği hücreler yok sayıldığında `TryEvaluateMapExitMember` koşullarını sağlıyorsa ve en az bir üye donmamış `Y = 0` shredder şeridine değiyorsa **tüm grup aynı anda** `OpenFreefall` durumuna geçer (`TryEnterOpenFreefallGroupAtMapExit`).

### 5.3 `OpenFreefall` -> `Shredding` Aşamaları
- **Dayanak:** `Assets/Scripts/BlockShredder.cs` (`TickFreefallPieces`, `LimitFreefallDescentAboveObstacles`, `EnforceFreefallGroupLockstep`, `TryCaptureFreefallPieceAtCutter`, `FeedPieceIntoShredder`), `Assets/Scripts/PuzzlePiece.cs` (`TryBeginShredderExitHandoff`, `TryBeginOffBoardFreefallShredding`), `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.TryEnterOpenFreefallAtMapExit`, `TryBeginOffBoardShredding`).
- **Kurallar:**
  - `OpenFreefall` başladığında grid üzerindeki hücreler `PrototypeBoard.TryEnterOpenFreefallAtMapExit` içinde temizlenir (`Grid.ClearPiece`) ve parça `BlockShredder.activeFreefallPieces` listesine eklenir. Üstteki parçalar hemen yerçekimi ile aşağı kaymaya başlayabilir.
  - Parça `ShredderPhysicsFreefall` fizik katmanında (`KeepFreefallVertical` ile X ekseni ve rotasyon kilitli, yalnızca dikey `Dynamic` düşüş) ivmelenir; hızı `PhysicsFreefallMaxSpeed` ile sınırlanır.
  - Aynı anda düşen veya altta beslenen başka bir parça varsa üstteki parça onun tepesine bindirilmez (`LimitFreefallDescentAboveObstacles` hız ve konumu üstte tutar).
  - Birleşik grup üyeleri aynı dikey hız ve sapmada lockstep indirilir (`EnforceFreefallGroupLockstep`).
  - Parçanın en alt kenarı `cutterSeamY = ShredY - WheelRadius * GearClippingRatio` sınırını geçtiğinde (`BlockShredder.TryCaptureFreefallPieceAtCutter` → `PuzzlePiece.TryBeginOffBoardFreefallShredding`):
    - **Destruction tetiklenir:** `ReportDestroyed` burada çağrılır (`DestroyedPieceCount` artar, `Ice` sayaçları düşer, `FrozenShredder` sayacı düşer, `Box` sayacı düşer, `Key`/`Scissor` uçuşu burada başlar!).
    - Parça üzerindeki `PieceJointGraph` bağları tam bu anda koparılır (daha önce serbest düşüş boyunca grup halinde kalmışlardır) ve yay görselleri shredder moduna geçer.
    - `PieceState.Shredding` durumuna geçilir ve `FeedPieceIntoShredder` korutini parçayı kinematik olarak aşağı çekip render seviyesinde keser (`clipBounds`, voxel VFX ve ses). Maksimum güvenlik süresi `FeedPieceIntoShredder` içinde yerel `maxTime = 6.0f` değeridir.
  - Feed bittiğinde `TryDespawnPieceFromGrid` çalışır ve parça havuza iade edilir (`PieceState.Despawned`).

### 5.4 Legacy `ShredderPhysicsIsland` Yolu
- **Dayanak:** `Assets/Scripts/BlockShredder.cs` (`TryStartPhysicsIsland`), `Assets/Scripts/Gameplay/Shredder/ShredderPhysicsIsland.cs`, `Assets/Scripts/PuzzlePiece.cs` (`TryBeginShredderHandoff`, `TryEnterShredderPhysicsIslandHandoff`).
- **BELİRSİZ / Ölü Kod Durumu:** `BlockShredder.TryStartPhysicsIsland` (`private`) ve `PuzzlePiece.TryBeginShredderHandoff` (`public`) metotlarının aktif çağırıcısı **bulunmamaktadır**; aktif yol `PuzzleDragController.CapturePiecesAtShredderBoundary` → `BlockShredder.TryCapturePiece` (`OpenFreefall` hattı) üzerindendir. `PuzzlePiece.AdvanceShredderGridReleaseFrontier` da hiç çağrılmaz. Bu sınıfların yalnızca legacy/yedek kalıntı olup olmadığı belirsizdir.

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
  - Sayaç `0` olduğunda buz çözülür, parça `WakeUpGravity` ve `CapturePiecesAtShredderBoundary` ile anında yerçekimi/shredder kontrolüne girer.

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
- **Dayanak:** `Assets/Scripts/Core/Grid/PieceJointGraph.cs`, `Assets/Scripts/PrototypeBootstrap.cs` (`ConfigurePieceJoints`, `RegisterRevealBatchJoints`, `BreakJointsForPiece`), `Docs/Decisions/ADR-008-combined-block-leaves-map-as-group.md`.
- **Kurallar:**
  - Parçalar arasında tanımlanan `PieceJointDefinition` bağları `PieceJointGraph` üzerinde yönsüz bileşenler (connected components) oluşturur.
  - Aynı bileşendeki tüm parçalar tek bir rijit grup gibi sürüklenir, kanonik snap arar ve birlikte yerçekimine tabi olur.
  - Grubun herhangi bir üyesi kilitliyse (`Ice`, `Lock`, `Rope`) ya da sürüklemeye/yerçekimine kapalıysa (`RevealArea`) **tüm grup** hareket edemez/düşemez.
  - Grup shredder'a girerken bağlar `OpenFreefall` boyunca kopmaz (birlikte aşağı sarkarlar); bağlar yalnızca bir üye `cutterSeamY` kesim çizgisini geçip `TryBeginOffBoardFreefallShredding` başladığında koparılır.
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
- **Dayanak:** `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.Update`, `HasRemainingBoardPieces`, `TryTransitionGameState`), `Assets/Scripts/Gameplay/Reveal/RevealAreaCoordinator.cs` (`HasPendingRevealContent`), `Assets/Scripts/LevelProgressManager.cs`.
- **Kurallar:**
  - `GameState == Playing` iken:
    1. `BoardSnapshot.Pieces` içindeki **tüm** parçalar `PieceState.Despawned` durumuna ulaşmışsa (`!HasRemainingBoardPieces()`), **ve**
    2. Tüm `Box` ve `Elevator` alanları açılmışsa (`!revealAreaCoordinator.HasPendingRevealContent`)
    -> `PrototypeBoard.Update` içinde `TryTransitionGameState(GameState.LevelComplete)` çağrılır (ayrı bir `CompleteLevel` metodu yoktur).
  - `LevelProgressManager` görsel ilerleme çubuğunu ve uçan voxel'leri yönetir; kazanma kararını belirleyen otorite `PrototypeBoard`'dur (progress bar sadece kazanma paneli gecikmesinde görsel tamamlanma rolü oynar).

### 7.2 Kaybetme (`FailLevel` / `Result`)
- **Dayanak:** `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard.Update`, `UpdateBombTimers`, `NotifyPieceDestroyed`, `FailLevel`, `TryResumeAfterTimerExpiry`), `Assets/Scripts/LevelTimerUI.cs` (`ShowKeepOnPlayingPopup`, `continueTimeStages`, `continueCoinCosts`, `GetContinueSecondsForStage`, `GetContinueCoinCostForStage`).
- **Üç Bağımsız Kaybetme Yolu:**
  1. **Süre Bitimi (`TimeLimit > 0 && TimeRemaining <= 0`):**
     - **Final-Piece Grace (`finalShredderGraceSeconds`; alan varsayılanı `1.0f`, ama çalışma anında `ShredderConfig.finalPieceTimerGraceSeconds` ile üzerine yazılır — mevcut asset'te **1.8** sn):** Sahada yalnızca **1** aktif parça kalmışsa ve o parça `TimeRemaining <= finalShredderGraceSeconds` anında shredder kesimine girdiyse `finalShredderOutcomeLocked = true` olur ve süre sıfırlansa dahi oyuncu kaybetmez.
     - **Settled Kontrolü (`allSettled`):** Süre sıfıra indiğinde `finalShredderOutcomeLocked` yoksa tüm aktif parçaların fiziksel olarak durması (`Body.velocity.sqrMagnitude <= 0.01f && Mathf.Abs(Body.angularVelocity) <= 1f`) beklenir; sonra `WasTimerExpiryFailure = true` ile `FailLevel()` tetiklenir.
     - **Continue / Revive (`LevelTimerUI` & `TryResumeAfterTimerExpiry`):** Süre bitimiyle kaybedildiğinde "Keep on Playing" penceresi açılır. Coin ile aşamalı ek süreler (prefab'da `[60, 120, 180]` saniye, son aşama tekrar eder; maliyet `[900, 1900, 2900, 3900]` coin; aşama `board.TimerExpiryContinueCount` ile seçilir) veya reklam izleme (`liveAddsButton`) ile devam edilebilir. *(Not: `TryResumeAfterTimerExpiry` yorumunda "only one recovery per level" yazsa da kodda revive sayısını sınırlayan bir şey yoktur; sayaç yalnızca fiyat aşamasını seçer.)*
  2. **Bomba Patlaması:** Herhangi bir aktif bombanın süresi `<= 0` olduğunda anında `FailLevel()` (`WasTimerExpiryFailure = false`, coin revive sunmaz).
  3. **Bombanın Shredder Dışında Yok Edilmesi veya Tahta Altına Düşmesi:**
     - Defuse edilmemiş bomba shredder dışında imha edilirse (Rocket vb.) `NotifyPieceDestroyed` içinde anında `FailLevel()` tetiklenir.
     - `PrototypeBoard.Update` içinde herhangi bir parça `transform.position.y < removalHeight` (`-boardRows / 2 - 15`, `GravityLevelRuntime` tarafından ayarlanır) altına düşerse (shredder kilitli parçalar hariç) `ReportDestroyed()` + `ReleaseInstance()` ile kaldırılır. `Update` içinde ayrı bir bomba dalı yoktur; defuse edilmemiş bomba ise `NotifyPieceDestroyed` içindeki kural yüzünden `FailLevel()` tetikler.

---

## 8. Mekaniklerin Birbiriyle Etkileşimi

| Mekanik Çifti | Gerçekleşen Davranış | Dayanak (Dosya / Metot) |
|---|---|---|
| **Buzlu Blok (`Ice`) + Shredder** | Buzlu parça shredder ağzında (`Y = 0`) dursa bile `IsMovementLocked == true` olduğu için `ShredderCatchZone` tarafından içeri alınmaz; buz çözülene kadar ağızda bekler. Buz `0` olduğu anda otomatik yakalanıp kesilir. | `ShredderCatchZone.TryGetMapExitMemberModel`, `PuzzlePiece.RefreshFreezeState` |
| **Buzlu Blok + Bomba / Key / Lock / Rope / Scissor** | Parça üzerinde hem buz hem başka özel tip varsa buz çözülene kadar kilitli kalır; bomba geri sayımı buz çözülene kadar **duraklar**, diğer özel rozetler gizlenir. Buz çözülünce bomba sayacı akar ve özel tip görünür/aktif olur. | `PuzzlePiece.UsesIceCountdown`, `PuzzlePiece.RefreshFreezeState`, `PrototypeBoard.UpdateBombTimers` |
| **Buzlu Blok + Hammer** | Tek vuruşta buzu `1` düşürür; parça hala buzluysa hücre silmez ve bomba/lock/rope kırmaz. Ancak `DestroyedPieceCount` artmadığı için diğer buzların sayacını düşürmez. | `HammerBooster.ApplyHammerWholePieceHit`, `PuzzlePiece.TryChipIceWithHammer` |
| **Buzlu Blok + Rocket** | Hedef alınamaz (`IsMovementLocked`). | `RocketBooster.TryStartRocketImpact` |
| **Bomba + Shredder** | Güvenli imha yoludur. Parça `cutterSeamY` kesimine girip feed başladığında `IsBeingShredded` (hesaplanan özellik: feed modunda `true`) olur ve bomba zararsız sayılır. Bomba sayacı zaten `HandoffToPhysics` anından itibaren durur. | `PuzzlePiece.ReportDestroyed`, `PuzzlePiece.TryBeginOffBoardFreefallShredding` |
| **Bomba + Hammer** | İlk vuruş bombayı yerinde **defuse** eder (`DefuseBomb()`); hücre silinmez. İkinci vuruş normal parça gibi hücre kırabilir. | `PuzzlePiece.TryRemoveCellWithHammer` |
| **Bomba + Rocket** | Defuse edilmemiş bombayı Rocket ile kaldırmak **anında Level Kaybettirir (`FailLevel()`)**. Önce Hammer ile defuse edilmişse Rocket güvenle kaldırabilir. | `PrototypeBoard.NotifyPieceDestroyed`, `RocketBooster` |
| **Bomba + FreezeTimer** | FreezeTimer aktifken `IsTimerPaused == true` olduğu için hem level süresi hem tahtadaki tüm bombalar duraklar. | `PrototypeBoard.UpdateBombTimers`, `FreezeTimerBooster` |
| **Bomba + Box / Elevator** | Kutudan henüz **tamamen** çıkmamış (`HasLeftBox`) içerikteki bombanın sayacı kutu `Unlocked` olana kadar durur; kısmen çıkmak yetmez. Asansörde ise yalnızca kapı animasyonu (`Unlocking`) sırasında durur; `Locked` asansörün içeriği henüz tahtada yoktur. | `PrototypeBoard.UpdateBombTimers`, `RevealAreaCoordinator.IsPieceInBoxOrElevator` |
| **Combined (Joint) + Shredder** | Grup üyelerinden biri `Y = 0` çıkışına oturduğunda hemen parçalanmaz; **tüm ortaklar** engellere takılmadan çıkabiliyorsa birlikte `OpenFreefall`'a geçer. Bağlar ilk üye `cutterSeamY` kesim çizgisini geçtiğinde kopar. | `BlockShredder.TryCaptureJointGroupAtMapExit`, `BlockShredder.TryBeginOffBoardFreefallShredding` |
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

1. **Pinler (`PinDefinition`) ve Legacy `ShredderPhysicsIsland` / `TryBeginShredderHandoff`:**
   - `PinDefinition` grid üzerinde engel yaratmıyor ve yalnızca `CircleCollider2D` üretiyor; normal grid parçalarının collider'ları devre dışı olduğu için pinler şu an oyunda **işlevsiz** görünüyor. Aynı şekilde `BlockShredder.TryStartPhysicsIsland` ve `PuzzlePiece.TryBeginShredderHandoff` metotları hiç çağrılmıyor. Bunlar tamamen kaldırılacak legacy kodlar mı, yoksa ileride kullanılacak mı?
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
- **Reveal & Koordinasyon Mantığı (kısmen):** `Assets/Scripts/Gameplay/Reveal/RevealAreaCoordinator.cs` (`CanMovePiece`, `CanBeginInteraction`, `CanParticipateInGravity`, `RefreshElevatorOccupancy`), `KeyLockCoordinator.cs`, `RopeScissorCoordinator.cs`, `FrozenShredderCoordinator.cs` (not: `ShredderCatchZone` bir `MonoBehaviour`'dır, bu katmana girmez)

### 10.2 `MonoBehaviour` / Coroutine / Sahne Döngüsüne Bağlı Oyun Mantığı
- **`PrototypeBootstrap.cs` (`PrototypeBoard`):**
  - `Update()`: Level süre sayacı (`TimeRemaining`), bomba süreleri (`UpdateBombTimers`), tahta altı düşme eşiği (`removalHeight` kontrolü, **`Transform.position.y`** okur!), kazanma/kaybetme tespiti (`TryTransitionGameState(LevelComplete)`, `FailLevel`).
  - Çok sayıda alt sistemin sahipliği ve koordinasyonu tek büyük `MonoBehaviour` içinde tutulur.
- **`PuzzleDragController.cs`:**
  - `Update()` ve `FixedUpdate()` içinde sürükleme girdi işleme, alt-hücre stepping, düşüş retargeting (`RetargetActiveGridFalls`), yerçekimi tetiklemesi (`AdvanceGridGravityPresentation`) ve shredder yakalama taraması (`CapturePiecesAtShredderBoundary` → `BlockShredder.TryCapturePiece`).
- **`PuzzlePiece.cs`:**
  - Tüm modifier durumları (`IsFrozen`, `IsBomb`, `IsKeyLocked`, `IsRopeLocked`), bomba sayacı (`TickBombTimer`), `SplitDisconnectedCells` ve Rocket/Shredder handoff korutin/tween akışları `MonoBehaviour` üstünde tutulur (hem model hem görünüm rolü taşır).
- **`BlockShredder.cs`:**
  - `FixedUpdate()` içinde freefall adımlama (`TickFreefallPieces`), besleme ilerleyişi (`TickActiveFeeds`), legacy fizik adası döngüsü ve `FeedPieceIntoShredder` korutini. Yakalama taraması burada değil, `PuzzleDragController` içindedir.
- **Booster ve UI Tetikleyicileri (`HammerBooster.cs`, `RocketBooster.cs`, `FreezeTimerBooster.cs`, `TimerBooster.cs`, `LevelTimerUI.cs`, `BoosterButton.cs`):**
  - Çoğu booster etkisi görsel `DOTween` veya `Coroutine` tamamlanma callback'ine (`OnComplete`, `ActivateFreezeFromPresentation`) bağlı olarak state tüketir / uygular (`HammerBooster.Update`, `RocketBooster.Update`, `TimerBooster.Update`, `FreezeTimerBooster.Update`).

### 10.3 Unity Fiziği (`Physics2D`, `Rigidbody2D`, `Collider2D`, `Physics2D.SyncTransforms`) Bağımlılıkları
1. **`OpenFreefall` Düşüş Simülasyonu (`BlockShredder.cs`, `PuzzlePiece.cs`):**
   - Parça `OpenFreefall`'a geçtiğinde `PuzzlePiece.ApplyLifecyclePhysicsProfile` → `ApplyOpenFreefallPhysicsProfile` tarafından `Rigidbody2D.simulated = true` (`Dynamic`, `ShredderPhysicsFreefall` katmanı) ve `Collider2D.enabled = true` açılır. Düşüş `Body.velocity` ve `KeepFreefallVertical` (`Body.position.x` & `Body.rotation` sabitleme) ile `FixedUpdate` fizik adımında gerçekleşir (`LimitFreefallDescentAboveObstacles`, `EnforceFreefallGroupLockstep`).
   - `cutterSeamY` kesim çizgisini geçme tespiti collider sınırları / parça konumu ve `PuzzlePiece.TryBeginOffBoardFreefallShredding` üzerinden fizik adımlarında tetiklenir.
2. **Timer Bitiminde Settled Kontrolü (`PrototypeBootstrap.cs` - `PrototypeBoard.Update`):**
   - Süre sıfırlandığında kaybetmeden önce aktif fizik parçalarının durup durmadığını belirlemek için `piece.Body.velocity.sqrMagnitude <= 0.01f && Mathf.Abs(piece.Body.angularVelocity) <= 1f` doğrudan `Rigidbody2D` üzerinden okunur.
3. **Hammer Bölünmesinde Anlık Fizik Senkronizasyonu (`PuzzlePiece.cs` - `SplitDisconnectedCells`):**
   - Kopan parçalar havuzdan üretildikten hemen sonra `Physics2D.SyncTransforms()` çağrılır.
4. **Engel & Harita Çarpışıcıları (`GravityLevelRuntime.cs` - `CreateMapCollisionBlocks`, `CreateObstacles`, `CreatePin`):**
   - Harita duvarları, engeller ve kullanılmayan pinler sahnede `BoxCollider2D` / `CircleCollider2D` oluşturur (`BlockShredder.CanAdmitPieceAtMapExit` bu collider'ları kontrol etmez).
5. **Legacy Fizik Adası Kalıntıları (`ShredderPhysicsIsland.cs`, `BlockShredder.TryStartPhysicsIsland`):**
   - `Physics2D` temas/ada mantığı için yazılmış ancak aktif akışta çağrılmayan collider/rigidbody bağımlı sınıf mevcuttur.
