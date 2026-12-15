# Devir Dokümanı (Claude Code Handoff)

Bu dosya, projenin mevcut durumunu, test altyapısını, **Bugfix** gündemini ve **Aşama 5–9 (Saf C# Solver)** hazırlığını başka bir kodlama ajanına (Claude Code) eksiksiz devretmek için hazırlanmıştır. Doğrulanamayan veya incelenmemiş noktalar tahmin yürütülmeden **"bilinmiyor"** olarak işaretlenmiştir.

*(Not: macOS APFS dosya sistemi büyük/küçük harf duyarsız (`core.ignorecase = true`) olduğu ve repoda klasör `Docs/` adıyla izlendiği için `docs/HANDOFF.md` ile `Docs/HANDOFF.md` aynı dosyadır.)*

---

## 1. GENEL

### Git ve Çalışma Dizini Durumu
* **Çalışma branch'i:** `main`
* **Bu güncelleme öncesi son commit'ler (`HEAD`):**
  * `dc9fd7a171a8cbf988931f2521655eb6c7223d0a` — `docs(handoff): add Claude Code handoff summary` (Solver oturumu devir özeti)
  * `a86911b705674b751ebc6a828f4060f3ea8b4c3f` — `chore(tools): add Unity batchmode test runner script` (son kod/araç commit'i)
  * `beedb06e3e208301164e22a1937e89789678058b` — `docs(solver): record finalized Phases 5-9 design decisions`
  * `980354c781e2dcbc09d30f814b69836242d1705c` — `docs(solver): add Phases 5-9 pure C# solver plan`
  * `c14a34450f6d5fa90afbe50efe6a2024e3eae75c` (`origin/main`, `origin/HEAD`) — `Aşama 4 tamam`
* **`git status` temiz mi?** **Hayır.** Çalışma dizininde unstaged (stage edilmemiş) 3 değiştirilmiş dosya vardır ve bu devir commit'inde hiçbirine dokunulmamıştır:
  1. `M Assets/.DS_Store` — macOS Finder metadata'sı; asla commit edilmemelidir.
  2. `M Assets/Levels/Campaign/Level57.asset` — Unity Editor yeniden serileştirme farkı (`difficulty: 0`, eski `bombCounterFontSize: 36` satırlarının kalkması, boş `lockKeyPieceId` / `ropeScissorPieceIds` / `frozenShredderSections` alanları); kullanıcı niyeti **bilinmiyor**, kullanıcıya sorulmadan commit edilmemeli ve geri alınmamalıdır.
  3. `M Assets/Tests/Editor/CombinedBlockGravityAndShredderTests.cs` — Bugfix Madde 1 (Level 25 queue'ya giren bloğun obstacle içinden geçmesi) için yazılmış ve **RED (başarısız) olduğu doğrulanmış** `QueuedPieceUnderObstacle_Level25Scenario_StaysOnGridAndNeverPenetratesObstacleAbove` EditMode testi; üretim düzeltmesi henüz yazılmamıştır.

### Unity Sürümü ve Test Çalıştırma
* **Unity sürümü:** `2022.3.62f2` (`2022.3.62f2 (7670c08855a9)` — `ProjectSettings/ProjectVersion.txt`)
* **Unity binary yolu:** `/Applications/Unity/Hub/Editor/2022.3.62f2/Unity.app/Contents/MacOS/Unity`
* **Test script'i ve tam komutu:**
  ```bash
  env -u USERPROFILE ./Tools/run_unity_tests.sh
  ```
  * `Tools/run_unity_tests.sh` sırayla tüm `EditMode` ve `PlayMode` testlerini `-batchmode -nographics -projectPath <repo> -runTests` ile çalıştırır, XML ve log çıktılarını `${UNITY_TEST_ARTIFACT_DIR:-/tmp/gravity_unity_tests}` altına yazar, kırık testleri konsola özetler ve derleme veya test hatasında sıfır dışı çıkış kodu döner.
  * **Kritik `USERPROFILE` notu:** Bazı IDE/ajan kabukları macOS'ta `USERPROFILE=/Users/...` değişkenini ortamda bırakır. Bu değişken tanımlıyken Unity `Bee.Stevedore` derleyicisi `'cache-folder' could not be inferred from environment` (`ExitCode 134`) hatasıyla derlemeyi kırar. Bu yüzden komutu `env -u USERPROFILE` ile çalıştırın.
  * **Tekil test filtreleme komutu** (`Tools/run_unity_tests.sh` filtre argümanı almaz; TDD sırasında tek testi hızlı koşturmak için):
    ```bash
    env -u USERPROFILE /Applications/Unity/Hub/Editor/2022.3.62f2/Unity.app/Contents/MacOS/Unity \
      -batchmode -nographics -projectPath "$(pwd)" -runTests \
      -testPlatform EditMode -testFilter "<TestAdi>" \
      -testResults /tmp/gravity_unity_tests/single.xml -logFile /tmp/gravity_unity_tests/single.log
    ```
  * *Not:* `Tools/run_unity_tests.sh` eklendikten sonra tam paket olarak script üzerinden henüz uçtan uca koşturulmadı; aşağıdaki tam sayılar doğrudan aynı `-batchmode -runTests` çağrılarından alınmıştır.
* **Batchmode için Unity Editor kapalı olmalı mı?** **Evet, zorunlu.** Aynı proje dizininde masaüstü Unity Editor açıkken (`Temp/UnityLockfile` aktifken) ikinci bir Unity batchmode süreci proje kilidi nedeniyle çalışmaz (`Another Unity instance is running with this project open`). Koşu öncesi Editor'ün kapalı olduğu doğrulanmalıdır.

### Son Test Sonuçları
* **Son tam koşu (`c14a34450` temiz kod tabanı üzerinde):**
  * **EditMode:** **230 / 237 geçti, 7 kaldı** (`CorePurityTests`: **1 / 1 geçti**, `DragSimulationTests`: **7 / 7 geçti**).
  * **PlayMode:** **53 / 54 geçti, 1 kaldı** (`FineGridDragStepperPlayModeTests` ve `ConcurrentDragAndGravityPlayModeTests` dahil tüm sürükleme/yerçekimi PlayMode testleri geçti).
* **Kirli çalışma dizinindeki tekil koşu (Bugfix oturumu):**
  * `CorePurityTests`: **1 / 1 geçti**.
  * Unstaged `CombinedBlockGravityAndShredderTests.QueuedPieceUnderObstacle_Level25Scenario_StaysOnGridAndNeverPenetratesObstacleAbove`: **0 / 1 geçti (1 kaldı — beklenen TDD RED durumu)**; düzeltme yapılana kadar tam EditMode koşusunda kalan sayısını `7` yerine `8` yapacaktır.

#### Bilinen / Ertelenen Kırık Testler (7 EditMode + 1 PlayMode) ve Nedenleri
1. **`FeatureMilestoneTests.GetFeatureTargetNameForLevel_ReturnsExpectedSlotAndKind`** (3 kırık vaka: Level 47 `Elevator`, Level 64 `KeyLock`, Level 81 `RopeBlock`) ve **`FeatureMilestoneTests.LevelSequence_ContainsExpectedFeatureIntroductionLevels`** (1 kırık: Level 47 `Elevator`):
   * **Nedeni:** Kampanya levelleri güncellenirken ve `Assets/Resources/LevelSequence.asset` içinde 49. sıraya `Assets/elevator_intro2.asset` eklendiğinde mekanik tanıtım sıraları kaydı (`HUD Level 47` = `Level47.asset` Ice+Box içeriyor, Elevator `HUD Level 48`'de başlıyor; `HUD Level 64` = `Level63.asset` yalnız Bomb içeriyor). Kullanıcı bu milestone testi senkronizasyonunu sonraya erteledi.
2. **`BombPresentationTests.IceCountdown_WaitsUntilMapExitedPieceReachesShredder`**:
   * **Nedeni:** Önceki aşamalardan kalan kırık. EditMode'da `AddComponent<PuzzlePiece>()` çağrıldığında `OnEnable()` otomatik tetiklenmediği için parça `PuzzlePiece.ActivePieces` listesine kaydolmuyor ve `PrototypeBoard.OnPieceCommittedMapExit` sahnesiz (`exitedPiece == null`) dalına girip `DestroyedPieceCount++` yapıyor.
3. **`BombPresentationTests.HammerHitOnLock_TargetsLockBadgeCenter_AndSplitsLockInTwoHalves`**:
   * **Nedeni:** Önceki değişikliklerden kalan kırık; kilit kırma efektinin `SpriteSplitBreakEffect` yapısına geçmesi sonrası testin `iceSlots` içinde `"Lock Break Left"` / `"Lock Break Right"` araması güncellenmemiş.
4. **`RopeBlockTests.LockedTapUnlockSources_ExcludeFrozenAndRevealContainedScissorsAndKeys`**:
   * **Nedeni:** Önceki değişikliklerden kalan kırık; EditMode'da `CreateConfiguredPiece` -> `AddComponent<PuzzlePiece>()` sonrasında `OnEnable()` çağrılmadığı için `PuzzlePiece.ActivePieces` boş kalıyor.
5. **`FrozenShredderPlayModeTests.FrozenWheel_DoesNotRotate_AndPoolReturnClearsFrozenState`** (PlayMode):
   * **Nedeni:** `-nographics` batchmode'da `10` adet `yield return null` karesi toplam `~1–2 ms` sürdüğü için tekerlek dönüş açısı `> 0.5°` eşiğinin altında (`~0.35°–0.39°`) ölçülüyor (headless zamanlama hassasiyeti).

### Alınan Önemli Kararlar ve Nedenleri
* **Saf C# Çekirdek Sınırı (`Assets/Scripts/Core/Simulation/` + `CorePurityTests.cs`):** Yerçekimi (`GravityResolver`), harita çıkışı (`MapExitResolver`, `BoardSimulationResolver`), sonuç değerlendirme (`BoardOutcomeResolver`), sürükleme (`DragMoveResolver`, `DragSessionState`) ve kanonik bırakma (`ReleaseSnapResolver`) tamamen saf C#'tır; `UnityEngine`, `UnityEditor`, rastgelelik ve saat API'si yasaktır. Nedeni: animasyon hızından bağımsız determinizm ve sahnesiz Solver (Aşama 5–9).
* **Sabit Nokta Sürükleme Ölçeği (`FixedScale = 65536`, `AxisDeadzoneTicks = 1310`):** `DragSessionState.cs` alt-hücre ilerlemesini fine hücrenin `1/65536`'sı tamsayı tick olarak tutar (`FineCellThresholdTicks = 65536`, `ClampedMaxRemainderTicks = 65535`, `MaxSubSteps = 256`).
  * *Önemli değer notu:* Görev metninde örnek olarak `AxisDeadzoneTicks = 1280` geçmiş olsa da **`c14a34450` ile commit edilen gerçek üretim değeri `AxisDeadzoneTicks = 1310`'dur** (`0.02 * 65536 = 1310.72` köşe yuvarlama ölü bölge eşiği). `DragSimulationTests` bu değere göre doğrulama yapar.
  * *Nedeni:* İlk denenen `1/1024` ölçeği `subdivisions = 4` iken `0.000122u` kuantizasyon farkı üretip `FineGridDragStepperPlayModeTests` içindeki `±0.0001f` pozisyon toleransını aştığı için `65536`'ya yükseltildi.
* **Görsel Öncelik ve Kural Bağımsızlığı (`ADR-010`):** Kural çekirdeği düşüş tween'lerini (`PieceGridFallView.IsAnimating`) beklemez; sürükleme her zaman önceliklidir ve animasyon ortasında tutulan parça anında committed grid konumuna oturur.
* **Spiral / Birleşik Blok Shredder Kuralı (`ADR-009` Korundu — Kullanıcı Onaylı):** Birleşik gruptan alt satırda (`y = 0`) açık shredder üstüne oturan üye bağını kırıp tek başına çıkabilir (`ADR-009`), **ancak** havadan (`y > 0`) düşerken asla yarı yolda ayrılmamalı; yalnız `y = 0`'a ulaştığında ayrılabilir.
* **Bugfix Çalışma Kuralı (Kullanıcı Onaylı):** Her hata için önce onu yeniden üreten bir EditMode testi (mümkünse saf çekirdekte) yazılır, testin **kırmızı (RED)** olduğu doğrulanır, ardından düzeltilip **yeşil (GREEN)** doğrulanır ve **her madde ayrı commit** olarak kaydedilir.
* **`AGENTS.md` Bağımsız `agy` İncelemesi:** `CLAUDE.md` uyarınca bu iş akışı yalnız Codex ortamı içindir (Claude Code için devre dışıdır); ayrıca `gemini-4-argon-high` model kimliği kurulu `agy` CLI'da geçersizdir ve kullanıcı Aşama 5 için de bu adımı atlama kararı vermiştir.

---

## 2. BUGFIX BAŞLIĞI

### Madde Bazlı Durum Özeti

1. **Queue'dan engel içinden geçme (Level 25):** **`yarım`**
   * **Nerede kaldı:** `Assets/Tests/Editor/CombinedBlockGravityAndShredderTests.cs` sonuna Level 25 topolojisini (`7x9, sub=4`, `X=3..6, Y=4` -> `fineY=16..19` engel barı altında bekleyen `2x2` sarı blok ve `fineY=0..9` içine taşan aktif `OpenFreefall` kuyruğu) yeniden üreten `QueuedPieceUnderObstacle_Level25Scenario_StaysOnGridAndNeverPenetratesObstacleAbove` testi eklendi (unstaged) ve çalıştırılarak **RED (`Expected: Placed, But was: OpenFreefall`)** olduğu doğrulandı. Üretim koduna henüz dokunulmadı.
   * **Kök neden:** `BoardSimulationResolver.ResolveToRest` tek karede tüm zinciri çözerken alttaki parça `MapExit` yaptığında `snapshot.Grid.ClearPiece` grid hücrelerini hemen boşaltıyor; fakat aktif `OpenFreefall`/`Shredding` gövdesi hâlâ `0 <= fineY < Rows` hücrelerine taşıyor. Üstteki sarı blok aynı karede `y = 0`'a düşüp `OpenFreefall`'a giriyor; `BlockShredder.LimitFreefallDescentAboveObstacles` (`minGap < 0`) onu kuyruktaki parçanın tepesine (`body.position.y -= minGap`) iterek üstteki `Blocked` engele (`fineY=16..17`) sokuyor.
   * **İlgili dosyalar:** `Assets/Tests/Editor/CombinedBlockGravityAndShredderTests.cs`, `Assets/Scripts/Core/Simulation/IBoardRuleQueries.cs`, `Assets/Scripts/Core/Simulation/MapExitResolver.cs`, `Assets/Scripts/Core/Simulation/GravityResolver.cs`, `Assets/Scripts/PrototypeBootstrap.cs` (`PrototypeBoard`), `Assets/Scripts/BlockShredder.cs`, `Assets/Scripts/PuzzleDragController.cs`.
   * **Bir sonraki somut adım:**
     1. Testte `TryGetActiveCellVerticalExtents` öncesine `Physics2D.SyncTransforms();` ekle.
     2. `IBoardRuleQueries` arayüzüne `bool IsCellOccupiedByShredderQueue(GridCoordinate cell);` ekle (test fake'lerinde varsayılan `false`).
     3. `PrototypeBoard` içinde aktif `OpenFreefall` ve kesici çizgi (`ClippingSeamY`) üstü `Shredding` gövdelerinin (ve `BlockShredder.Instance != null` iken henüz `BeginCommittedOpenFreefall` çağrılmamış yeni `MapExit` parçalarının `ExitAnchor` hücrelerinin) `0 <= y < Rows` içindeki örtüşmesini sıfır-alloc damgalı `int[,]` tabloda tut.
     4. `MapExitResolver` ve `GravityResolver` içinde `IsCellOccupiedByShredderQueue` hücrelerine girişi/çıkışı engelle; `PrototypeBoard.CollectShredderOrOccupiedBelow` bu hücreleri shredder desteği saysın (böylece bekleyen parça kaba satıra yukarı kırpılıp engele itilmez); `BlockShredder` tahta içi tepe fine satırı her azaldığında `PuzzleDragController.WakeUpGravity()` çağırsın; `PuzzleDragController.UpdateFallingVisualFloors` görsel tabanı asla başlangıç yüksekliğinin / üstteki `Blocked` engelin üstüne itmesin.
     5. `ShredderCatchZone_FallingPieceAdmissionRequiresArrivalNearBottom_AndClearCorridor` testindeki `Y=0` taşma beklentisini güncelle, testleri yeşile çevir ve tek commit yap.

2. **Queue'daki bloğun içinden sürükleme:** **`başlanmadı`** *(kök neden tespit edildi)*
   * **Nerede kaldı / Kök neden:** Kuyruktaki `OpenFreefall`/`Shredding` parçalar grid'den silindiği ve `DragMoveResolver` / `PrototypeBoard.CanMovePiece` shredder kuyruğunun tahta içine (`0 <= y < Rows`) taşan hücrelerini engellemediği için başka bir blok kuyruktaki bloğun içinden sürüklenebiliyor.
   * **İlgili dosyalar:** `Assets/Scripts/Core/Simulation/DragMoveResolver.cs`, `Assets/Scripts/PrototypeBootstrap.cs`, `Assets/Tests/Editor/DragSimulationTests.cs`.
   * **Bir sonraki somut adım:** Madde 1 commit'lendikten sonra `DragSimulationTests.cs` içinde `IsCellOccupiedByShredderQueue == true` hücrelerine sürükleme yapan başarısız (RED) test yaz; ardından `DragMoveResolver` ve `PrototypeBoard.CanMovePiece` içinde bu hücrelere sürüklemeyi reddet, yeşili doğrula ve ayrı commit yap.

3. **Elevator'ın shred'i beklemesi:** **`başlanmadı`** *(kök neden tespit edildi)*
   * **Nerede kaldı / Kök neden:** `Assets/Scripts/Gameplay/Reveal/RevealAreaCoordinator.cs` içindeki `RefreshElevatorOccupancy` (satır ~1046) `model != null && model.State != PieceState.Despawned && IntersectsArea(model, model.Anchor, bounds)` kontrolü yapıyor. Parça `y = 0`'dan `MapExit` yaptığında `ClearPiece` `model.IsOnBoard = false` yapıyor ancak `model.Anchor` `(x, 0)` kalıyor ve `State` shred korutini bitene kadar (`~1.5 sn`) `OpenFreefall` -> `Shredding` kaldığından üst hücreleri `origin.y = 4` olan Elevator alanı ile kesişmeye devam ediyor.
   * **İlgili dosyalar:** `Assets/Scripts/Gameplay/Reveal/RevealAreaCoordinator.cs`, `Assets/Tests/Editor/ElevatorGravityTests.cs`.
   * **Bir sonraki somut adım:** `ElevatorGravityTests.cs` içine üstteki parça `OpenFreefall`/`Shredding` (`IsOnBoard == false`, `State != Despawned`) olduğunda Elevator'ın `Despawned` beklemeden anında açıldığını doğrulayan RED test yaz; `RefreshElevatorOccupancy` koşuluna `model.IsOnBoard` ekle, testi yeşile çevir ve ayrı commit yap.

4. **Bomba patlayınca tüm blokların patlaması:** **`başlanmadı`**
   * **Mevcut durum:** Bu oturumdaki görev listesinde yer almadı ve git geçmişinde tüm blokları patlatan bir commit yok. Mevcut kodda (`Assets/Scripts/PrototypeBootstrap.cs` `PlayBombExplosion`, `Assets/Scripts/Presentation/VFX/BombExplosionPresentation.cs`) bomba süresi bittiğinde yalnızca patlayan bomba parçası gizlenip (`bomb.HideForBombExplosion`) tek patlama VFX'i oynatılıyor. İstenen tam görsel/oynanış davranışı **bilinmiyor** (uygulama öncesi kullanıcıya sorulmalı).

5. **Level 8 / Level 51 spiral ayrılma:** **`başlanmadı`** *(kök nedenler tespit edildi, kullanıcı `ADR-009`'un korunmasını onayladı)*
   * **Level 8 kök nedeni (`Assets/Levels/Campaign/Level8.asset`):** Havadan (`y > 0`) açık shredder üstüne düşen birleşik grupta `BoardSimulationResolver.ResolveToRest` tek çağrıda hem grubu `y = 0`'a indiriyor hem de daha görsel düşüş başlamadan (`rows 2..4`'teyken) alt üyenin `MapExit` + `JointSpringPresenter.PrepareForShredder` + `RemoveJointsForMember` adımlarını çalıştırıyor; ardından `PuzzleDragController` (`ResolveFallStartSpeedBounds`, `UpdateFallingVisualFloors`) bağı kopmuş üyeleri sütun bazında ayrı hız/taban ile sınırladığı için spiral üyeler havada ayrılıyor.
   * **HUD Level 51 kök nedeni (`Assets/Levels/Campaign/Level50.asset` — dikkat: `LevelSequence.asset` indeks 48'deki `Assets/elevator_intro2.asset` nedeniyle HUD Level 51 = `Level50.asset`!):** `Piece 6` (`piece-ea4be596cdbf2461ebc64ae445d1c5c2-0005-00`, pembe `1x2`) başlangıçta doğrudan açık shredder satırında (`[(4, 0), (4, 1)]`, `origin: {x: 12, y: -6}`) duruyor; partneri `Double Vertical 21` (`[(3, 1), (3, 2)]`) altında `(3, 0)` buzlu blokla tutulduğu için oyun açılır açılmaz `Piece 6` bağını kırıp tek başına çıkıyor.
   * **İlgili dosyalar:** `Assets/Scripts/Core/Simulation/BoardSimulationResolver.cs`, `Assets/Scripts/PuzzleDragController.cs`, `Assets/Levels/Campaign/Level50.asset`, `Assets/Scripts/Presentation/Views/JointSpringPresenter.cs`.
   * **Bir sonraki somut adım (2 ayrı commit):**
     1. **Level 8:** `y > 0`'dan düşen birleşik grubun `y = 0`'a inene kadar bağını kırmadığını ve düşüş boyunca üyelerin göreli Y farkının korunduğunu doğrulayan RED test yaz; `BoardSimulationResolver` içinde aynı iterasyonda `movedGravity == true` ile yukarıdan yeni inen birleşik grup üyesinin `MapExit`/bağ koparma adımını iniş sonrasına bırak (başlangıçta zaten `y = 0`'da olan grup üyesi ilk çağrıda çıkmaya devam etmeli) ve `PuzzleDragController` içinde bağlı grup üyelerine ortak hız sınırı / ortak görsel taban yükseltmesi uygula.
     2. **HUD Level 51 (`Level50.asset`):** `JointSpringPresenter.CalculateJointGeometry` içindeki `localBlockOrigin` hesabını kontrol et; `Level50.asset` başlangıç `ResolveToRest` koşusunda `exits.Count == 0` ve `JointCount == 1` bekleyen RED test yaz; `Piece 6`'yı `Elevator 4` içine `[(4, 1), (4, 2)]` (`origin: {x: 12, y: -2}`) konumuna alıp joint `endpointA.localBlockOrigin` değerini hizala.

6. **Level 14 açılışta düşme (ve U-spiral bloğun diğer blokların içinden geçip hareket ettirilememesi):** **`başlanmadı`** *(kök neden tespit edildi, kullanıcı çözümü onayladı)*
   * **Kök neden & dosyalar:** `Assets/Levels/Campaign/Level14.asset` içindeki `Obstacle 3` (`gridCell: {x: 6, y: 2}`) ve `Obstacle 4` (`gridCell: {x: 7, y: 2}`), U-spiral grubun `Double Vertical 24` (`[(6, 2), (6, 3)]`) ve `Single 25` (`[(7, 2)]`) parçalarının altında gizli engel olarak kalmış. `LevelBoardSnapshotBuilder.Build` önce engelleri `Blocked` işaretlediği için bu iki üyenin grid yerleşimi `BlockedCell` hatasıyla reddediliyor (`snapshot.Issues.Count == 2`), `(6, 3)` boş kaldığından açılışta üstteki pembe L (`Piece 16`) onun üstüne düşüyor ve `(6, 2)`/`(7, 2)` `Blocked` olduğundan tüm parçalar temizlense bile U-spiral grup kımıldayamıyor.
   * **Bir sonraki somut adım:** `Level14.asset` için `snapshot.Issues.Count == 0` ve diğer parçalar silindiğinde U-spiral grubun sürüklenebildiğini doğrulayan RED EditMode testi yaz; `Level14.asset` içinden yalnız `(6, 2)` ve `(7, 2)` engellerini kaldır (`(0, 0)` ve `(8, 0)` engelleri kalsın), yeşili doğrula ve commit et.

7. **Level 11 L blok görseli (ve Level 24 mavi L blok görseli):** **`kullanıcı kontrolü bekliyor`** *(analiz tamamlandı; koda kök neden yorumu ve tanı testi henüz commit'lenmedi — **`yarım`**)*
   * **Kök neden (%100 Görsel / Atlas Çizimi — Mantık Hatası Değil):**
     * `Level11.asset` (`Piece 3` yeşil L, `Piece 4` mavi L -> `BB_3x2_L_D`, `465x310 px`) ve `Level24.asset` (`Piece 4` mavi 2x2 köşe L -> `BB_2x2_C`, `310x310 px`) grid/collider geometrisi tamdır ve `PuzzlePiece.RefreshWholePiecePresentation` tümünü izotropik (`localScale.x == localScale.y`, `155 px / blok`) ölçekler.
     * Hata `Assets/Art/BrickBlocks.png` ve `_ShineMask` dokusu `Assets/Art/BrickBlocks_Dark.png` içindedir: `BB_3x2_L_D` (`rect: x=1198, y=1382, 465x310`) üst dikey kolu `x = 310` modül sınırı yerine `+4 px` sağdan (`x = 314..458`, `150–151 px` yerine `145 px` genişlikte) çizildiği için üst 4 stud alt modülle hizayı kaçırır ve iç dikey kenarda geniş boşluk oluşur; `BB_2x2_C` (`rect: x=54, y=1369, 310x310`) içinde de iç kol boşluğu (`8 px`) dış kenara (`2–3 px`) göre asimetriktir.
   * **Bir sonraki somut adım:** Kullanıcı kuralı gereği PNG/atlas düzeltmesine dokunulmayıp Unity'de kullanıcıya bırakılacak; `Assets/Editor/PieceShapeVisualConfigAuthoring.cs` (veya `PuzzlePiece.RefreshWholePiecePresentation`) içine ve `Docs/KnownIssues.md` dosyasına bu piksel kök nedenini kayıt altına alan yorum + ölçek/grid bütünlüğü tanı testi eklenip commit edilmeli.

8. *(Bu oturumdaki ek madde — Madde 10)* **Level 20 seçili/sürüklenen bloğun diğer blokların altında/üstünde görsel çakışması:** **`başlanmadı`** *(kök neden tespit edildi, kullanıcı çözümü onayladı)*
   * **Kök neden & dosyalar:** `PuzzlePiece.SetSelected(true)` -> `PieceLiftView.Lift` seçili parçayı `1.06x` büyütüp dış çerçevesini `sortingOrder = 20` ve gölgesini `sortingOrder = 4` yapıyor, ancak parçanın kendi tuğla `SpriteRenderer`'ları `sortingOrder = 5`'te (duran bloklarla aynı değerde) kaldığı için komşu duran bloklar büyüyen parçanın beyaz çerçevesinin içine çiziliyor (`Assets/Scripts/PuzzlePiece.cs`, `Assets/Scripts/Presentation/Views/PieceLiftView.cs`, `Assets/Scripts/Presentation/Views/JointSpringPresenter.cs`, `Docs/Presentation.md`).
   * **Bir sonraki somut adım:** Seçili parça + birleşik grup üyeleri + yaylar + lift gölgesinin duran blokların (`5..12`) üstünde, shredder ağız gölgesi/dişlilerinin (`24+`) altında sıralandığını ve bırakıldığında eski değerine döndüğünü doğrulayan RED EditMode testi yaz; uygula, `Docs/Presentation.md` tablosunu güncelle ve commit et.

9. **Booster dağıtılmaması:** **bilinmiyor**
   * **Repo bulgusu:** Bu oturumda ele alınmadı. `BoosterEconomyService` (`47c55e4b4`) ve `BoosterInventoryService` (`0934f6487`) `Scene1.unity` üzerinde `BoosterEconomyConfig.asset` ile bağlıdır; ancak `Assets/Config/Boosters/BoosterEconomyConfig.asset` içindeki `periodicRewardBands` yalnızca `Levels 14-25`, `Levels 26-45` ve `Levels 46-68` (`maxLevel: 68`) aralıklarını kapsar (**Level 69–100 için periyodik ödül bandı tanımlı değildir**). Kullanıcının kastettiği sorunun Level 68 sonrası mı yoksa başka bir akış mı olduğu **bilinmiyor**.

10. **Hammer/Roket FTUE'de "1" yazıp kullanılamaması:** **bilinmiyor**
    * **Repo bulgusu:** Daha önce `151da3d4a` (`fix(tutorial): keep hammer/rocket first-use target armed after a stray tap`) ve `6744f2f80` (`BoosterButton.RemainingCount` içinde lazy `HasBoosterType` düzeltmesi + `UnregisterButton`) commit'lenmiştir. Mevcut kodda dikkat çeken olası nokta: `HammerBooster.ActivateHammerBooster` ve `RocketBooster.ActivateRocketBooster`, `boundBoard.IsEntranceInputLocked` doğruyken (seviye giriş animasyonu sürerken) tıklamayı reddeder. `6744f2f80` sonrası hatanın devam edip etmediği bu oturumda doğrulanmadığı için **bilinmiyor**.

11. **Level 18/26/27/28 sayaç ayarları:** **bilinmiyor** *(son git geçmişinde sayaç düzenlemesi yok)*
    * **Repo bulgusu:** `Level18.asset`, `Level26.asset`, `Level27.asset` dosyalarına `5ef98f25d` (2026-12-07) taşıma commit'inden beri dokunulmamış; `Level28.asset` içinde `ba76de657` yalnız bir parçanın hücrelerini küçültmüştür (mevcut `timeLimit`: L18=`300`, L26=`150`, L27=`150`, L28=`180`). İstenen hedef sayaç değerleri repoda kayıtlı olmadığından **bilinmiyor**.

12. **Combo sayacı:** **yapıldı (`36d215b3b`, `141be1d36`, `d92928469`, `6744f2f80`)** *(ek talep varsa **bilinmiyor**)*
    * Shredder kombo pitch artışı, görsel yoğunluğu ve ayrı `shredderComboAudioSource` yönlendirmesi bu commit'lerde tamamlanmıştır.

13. **Ses tetik mantığı:** **yapıldı (`d92928469`, `6744f2f80`, `0934f6487`) — kulakla doğrulama bekliyor** *(ek talep varsa **bilinmiyor**)*
    * Arka plan müziği, Hammer özel kırma sesleri (Bomb/Lock/Rope/Ice), FreezeTimer sekans sesleri, Elevator/Box/LevelEntrance sesleri (`d92928469`, `6744f2f80`) ve `SoundFeedbackRuntime` `PlayerPrefs` tekilleştirmesi (`0934f6487`) commit edilmiştir.

14. **Haptic:** **yapıldı (`6744f2f80`, `0934f6487`) — cihazda elle doğrulama bekliyor** *(ek talep varsa **bilinmiyor**)*
    * `HapticFeedbackRuntime.SetPreference` / `IsVibrationEnabled` merkezileştirmesi (`0934f6487`) ve Hammer bomba imha haptic ayrımı (`6744f2f80`) commit edilmiştir.

15. **Hint (Idle Hint):** **yapıldı (`47c55e4b4`, `6744f2f80`, `ba76de657`)** *(ek talep varsa **bilinmiyor**)*
    * `IdleHintCoordinator.cs`, `IdleHintTests.cs` ve `IdleHintPlayModeTests.cs` eklendi ve güncel tahta/reveal kurallarıyla entegre edildi.

16. **Optimizasyon ayarları:** **yapıldı (`6744f2f80`, `0934f6487`, `bd6e5b894`)** *(ek talep varsa **bilinmiyor**)*
    * `6744f2f80`: Android/iOS IL2CPP (`ProjectSettings.asset`), `Application.targetFrameRate = 60` (`RuntimePieceFactoryBootstrap.cs`).
    * `0934f6487`: Tüm kalite profillerinde `vSyncCount: 0` (`QualitySettings.asset`) ve `HammerTargetCellOutlineView` materyal temizliği.
    * `bd6e5b894`: `PuzzlePiece` hedefleme sorting `List<T>` önbelleklemesi (sıfır GC tahsisatı) ve `BlockShredder` `StringComparison.Ordinal` düzeltmesi.

17. **Level 87'ye 63'ün dikeyi:** **bilinmiyor** *(uygulanmamış görünüyor)*
    * **Repo bulgusu:** `LevelSequence.asset` kayması nedeniyle HUD Level 63 = `Level62.asset` (`9x9`, 19 parça), dosya `Level63.asset` = HUD Level 64 (`6x8`, 19 parça); HUD Level 87 = `Level86.asset` (`9x12`, 47 parça, Rope Super Hard), dosya `Level87.asset` = HUD Level 88 (`7x10`, 30 parça, Rope Easy). Mevcut `Level86.asset` ve `Level87.asset` dosyalarının hiçbiri 63'ün dikey versiyonu değildir; hangi kaynak dosyanın hangi HUD/dosya slotuna konacağı kullanıcıyla netleştirilmelidir.

### Gözle / Kulakla / Elle Doğrulama Gerektirenler
* **Gözle (Unity Sprite Editor / Sanat):** Level 11 ve Level 24 L blok görsel hatası (`Assets/Art/BrickBlocks.png` ve `Assets/Art/BrickBlocks_Dark.png` içinde `BB_3x2_L_D` dikey kolunun `+4 px` sağa kayık/`145 px` dar olması ve `BB_2x2_C` iç boşluk asimetrisi).
* **Gözle (Play Mode):** Bugfix maddeleri tamamlandığında Level 25 shredder kuyruğu + engel etkileşimi, Level 8 ve HUD Level 51 (`Level50.asset`) spiral yay ayrılma anı (`y = 0`), Level 14 U-spiral açılış ve sürükleme, Level 20 seçili blok/gölge sorting katmanı, Elevator'ın parça shred bitmeden açılması, çentikli ekran kamera safe-area çerçevelemesi (`b02bf4282`).
* **Kulakla (Play Mode / Cihaz):** Ses tetik mantığı, shredder kombo pitch artışı, FreezeTimer sekans sesleri, Hammer özel kırma sesleri ve Ayarlar ses/müzik anahtarları (`d92928469`, `6744f2f80`, `0934f6487`).
* **Elle (Gerçek iOS / Android Cihaz):** Haptic geri bildirimleri ve Ayarlar titreşim anahtarı (`HapticFeedbackRuntime` Editor'de `!Application.isEditor` nedeniyle titreşim üretmez) + mobil 60 FPS / `vSyncCount = 0` akıcılığı.

---

## 3. SOLVER BAŞLIĞI

### Aşama Durumu
* **Tamamlanan aşamalar:**
  * **Aşama 0 (`645cde0e2`):** Eksik görselli hamlede sonraki yerçekimi kuyruğunun düşmesi hatası düzeltildi.
  * **Aşama 1 (`d865d0845`):** `CorePurityTests` eklendi, kullanılmayan `GridGravityPlanner` silindi, `GridGravityMove` ayrıldı.
  * **Aşama 2 (`496fe8ae8`):** Yerçekimi saf C# çekirdeğe (`GravityResolver`) taşındı.
  * **Aşama 3a–3c:** Harita çıkışı ve yok olma sayaçları (`BoardSimulationResolver`, `MapExitResolver`, `MapExitEvent`, `IBoardRuleQueries`), kazanma/kaybetme (`BoardOutcomeResolver`), legacy fizik (`ShredderPhysicsIsland`) temizliği tamamlandı (`6744f2f80` ve öncesi).
  * **Aşama 4 (`c14a34450`):** Sürükleme ve bırakma kuralları (`DragSessionState`, `DragMoveResolver`, `ReleaseSnapResolver`) saf C#'a taşındı; EditMode/PlayMode testleri doğrulandı ve kullanıcı elle oynanış kontrolünü onayladı (*"kontrol ettim sorun yok"*).
* **Şu anki aşama:** **Aşama 5 başlangıcı — Aşama 5 henüz kodlanmadı.**
* **Aşama 5–9 Planı:** `Docs/SolverPlan.md` (`980354c78` ile oluşturuldu, `beedb06e3` ile kesinleşen kullanıcı kararlarıyla güncellendi). **Plan ve tüm tasarım kararları kullanıcı tarafından onaylanmıştır.**

### Solver İçin Alınan Tasarım Kararları
1. **Durum Temsili ve Eşitlik/Hash (`Aşama 5–6`):**
   * `GravityLevelDefinition` verisinden sahnesiz derlenen salt-okunur `HeadlessLevelData` tüm düğümlerce paylaşılır (engeller, pasif hücreler, parça şablonları, joint tanımları, `Box`/`Elevator` tanımları, `FrozenShredder` aralıkları).
   * Düğüm başına yalnızca kompakt değişen durum (`SolverState`) kopyalanır: dinamik `GridCells`, parça `(State, AnchorX, AnchorY, HasLeftBox)` slotları, `ActiveJointMask`, `DestroyedPieceCount`, `FrozenShredderRemaining[]`, `BoxRemaining[]` + içerik maskesi, `ElevatorUnlockedMask`, `ConsumedKeyMask`, `ConsumedScissorMask`.
   * Eşitlik ve 64-bit deterministik hash tamamen saf C# ile (`UnityEngine` / `System.Random` / adres olmadan) yazılacaktır.
2. **Hamle Tanımı ve Çekirdek Köprüsü (`Aşama 7`):**
   * **1 solver hamlesi** = `Placed` bir parçanın veya `PieceJointGraph` grubunun `DragMoveResolver.CanMoveSelectionBy` kurallarıyla fine-grid üzerinden ulaşabileceği geçerli bir **kanonik hedefe** (`Anchor % subdivisions == 0`) bırakılması (`PieceId`, `TargetCanonicalAnchor`).
   * Aday hedef dahili fine-BFS ile keşfedilir; yürütmede oyunun kendi `DragMoveResolver`, `ReleaseSnapResolver.TryCommitCanonicalSnapRelease`, `BoardSimulationResolver.ResolveToRest` ve `BoardOutcomeResolver.Evaluate` zinciri kullanılır.
3. **Arama Yöntemi ve Bütçe (`Aşama 8`):**
   * **Hibrit `BFS → A*`:** Küçük/orta levellerde kesin minimum hamleyi garantileyen **BFS** (`OptimalBfs`); düğüm bütçesine (`~150.000` durum) takılan büyük levellerde otomatik olarak heuristik **A\*** fallback'ine (`HeuristicAStar`) geçilir ve raporda kullanılan yöntem belirtilir.
   * Editor'de 99 level toplu doğrulama için `CancellationToken` ve progress bar'lı arka plan thread'i kullanılır (`Aşama 9`).
4. **Mekanik Kapsam Kararları:**
   * **Booster'sız Çözüm:** Kampanya doğrulamasında booster kullanmadan (`Hammer/Rocket/Timer = 0`) çözülebilirlik zorunludur.
   * **Bomba ve Level Süresi:** Arama içinde hard-fail yapmaz; rapor aşamasında *"en kısa çözüm N hamle / süre riski yüksek"* uyarısı gösterir. Revive kapsam dışıdır.
   * **Key/Lock ve Scissor/Rope (`3A — Kaskad Sonu Açılma`):** `Key`/`Scissor` `MapExit` yaptığında ilgili tüketim biti işaretlenir (kutu içinden yeni doğacak parçalar açık başlar), ancak tahtadaki mevcut `Lock`/`Rope` parçaları ilk yerçekimi/çıkış kaskadı durana kadar kilitli kalır; ilk kaskad durunca "animasyon bitti" fazıyla açılır ve ardından ikinci `ResolveToRest` kaskadı çalışır.
   * **Shredder Şeritleri ve `exitWidth`:** Tüm aktif tahta sütunları (`0..FineColumns-1`) shredder kabul edilir (`Obstacle`/pasif hücreler `MapExitResolver` tarafından zaten engellenir; `exitWidth` yalnız görsel/fizik çerçeve içindir). Yeni levellere buzlu shredder konması planlanmasa da mevcut kod uyumu için `FrozenShredder` desteği çekirdekte tutulacaktır.

---

## 4. DİĞER

### Ertelenen İşler
* **`FeatureMilestoneTests` ve Kampanya Tanıtım Sıralaması (Level 16 Ice / Level 23 Bomba / Level 47 Elevator / Level 64 KeyLock / Level 81 Rope vb.):**
  * `NewBoosterPanelView.GetFeatureTargetNameForLevel` şu an `4: Freeze_Timer`, `6: Hammer`, `8: CombinedBlock`, `10: Rocket`, `16: Ice_block`, `23: BombBlock`, `33: Box`, `47: Elevator`, `64: KeyLock`, `81: RopeBlock` sabit tablosunu kullanıyor; `LevelSequence.asset` kaymaları nedeniyle Level 47, 64 ve 81 milestone testleri kırık ve kullanıcı tarafından kampanya dizisi kesinleşene kadar ertelenmiş durumda.
  * **Ek `LevelSequence.asset` uyarısı:** `Assets/Resources/LevelSequence.asset` toplam **100** eleman içeriyor ve **HUD Level 89 (`guid: 2875ae192fd2c4ab2814d71d56c0a574`) ile HUD Level 99 (`guid: fe03ea92ed24640f5837500aeda67f52`) silinmiş/kırık asset GUID'lerine** işaret ediyor (toplu kampanya taramasında/Aşama 9'da null level üretecektir).
* **Önceki Aşamalardan Kalan Kırık Testler:** `BombPresentationTests` (2 test), `RopeBlockTests` (1 test), `FrozenShredderPlayModeTests` (1 test).
* **`Docs/KnownIssues.md` Kayıtlı Teknik Borçlar:** Kalibre edilmemiş harici sprite'lar için joint yay hizası cihaz kontrolü ve runtime üretilen `pin` objelerinin havuzlu/authored yapıya taşınması.
* **Saf C# Solver (Aşama 5–9):** Tasarım tamamlandı (`Docs/SolverPlan.md`), kodlama devir sonrası başlayacak.

### Dikkat Edilmesi Gereken Tuzaklar
1. **Saflık Kuralı (`CorePurityTests`) — Yorum Satırları Dahil Metin Taraması:**
   * `Assets/Tests/Editor/CorePurityTests.cs`, `Assets/Scripts/Core/Simulation/` altındaki tüm `.cs` dosyalarında ve sabit `CoreFiles` listesindeki 15 dosyada `File.ReadAllText` üzerinden doğrudan `source.Contains(...)` kontrolü yapar.
   * Yasaklı dizgeler: `"UnityEngine"`, `"UnityEditor"`, `"System.Random"`, `"new Random("`, `"DateTime"`, `"Stopwatch"`, `"Environment.TickCount"`. **Bu kelimeler bir yorum satırında (`// UnityEngine yok`) bile geçse `CorePurityTests` kırmızıya düşer!**
2. **HUD Level Numarası != `LevelN.asset` Dosya Adı (`Level 49+` Kayması):**
   * `Assets/Resources/LevelSequence.asset` içinde 49. sıraya (0-tabanlı indeks `48`) `Assets/elevator_intro2.asset` eklendiği için `1..48` arası birebir eşleşirken `49+` kaymıştır (ör. **HUD Level 51 = `Assets/Levels/Campaign/Level50.asset`**, **HUD Level 64 = `Level63.asset`**, **HUD Level 87 = `Level86.asset`**). Level bazlı her işte önce `LevelSequence.asset` üzerinden gerçek dosya doğrulanmalıdır.
3. **macOS Batchmode `USERPROFILE` Derleme Hatası (`Bee.Stevedore` Exit 134):**
   * Ortamda `USERPROFILE` değişkeni varsa Unity batchmode C# derlemesi patlar; komutları daima `env -u USERPROFILE` ile çalıştırın.
4. **Unity EditMode Testlerinde `OnEnable` Çağrılmaması (`PuzzlePiece.ActivePieces` Tuzağı):**
   * EditMode'da `new GameObject().AddComponent<PuzzlePiece>()` (veya `PrototypeBoard`, `ShredderCatchZone`) çağrıldığında `[ExecuteAlways]` olmayan bileşenlerin `OnEnable()` metodu otomatik çalışmaz. `PuzzlePiece` kendisini `OnEnable()` içinde `PuzzlePiece.ActivePieces` listesine kaydettiği için `OnEnable` tetiklenmezse `PrototypeBoard.FindActivePiece` `null` döner (`CanParticipateInGravity` `false` döner, `OnPieceCommittedMapExit` sahnesiz dala düşer).
5. **Derleme Sırası ve Reflection Tabanlı PlayMode Testleri:**
   * Üretim kodu kök `Assembly-CSharp.csproj` içinde, EditMode testleri `GravityPuzzle.EditorTests.csproj` (`Assets/Tests/Editor`), PlayMode testleri `GravityPuzzle.PlayModeTests.csproj` (`Assets/Tests/PlayMode`) içinde derlenir.
   * `StackedAndCombinedShredderPlayModeTests.cs` gibi PlayMode testleri üretim sınıflarının private/public alan ve metotlarına isimle (`Reflection`) erişir; alan veya metot adı değiştirirken reflection kullanan testler mutlaka taranmalıdır.
6. **Flaky / `-nographics` Zamanlama Duyarlı PlayMode Testleri:**
   * `-nographics` batchmode'da `yield return null` kareleri `~0.1 ms` sürebilir; fizik veya süre ilerlemesi bekleyen PlayMode testlerinde `WaitForFixedUpdate` kullanılmalıdır.
7. **Sahne / Prefab YAML Yasağı ve `git add -A` Yasağı (`CLAUDE.md`):**
   * `.unity` ve `.prefab` dosyaları elle metin olarak düzenlenmemelidir.
   * Çalışma dizininde unstaged dosyalar (`Assets/.DS_Store`, `Assets/Levels/Campaign/Level57.asset`, `Assets/Tests/Editor/CombinedBlockGravityAndShredderTests.cs`) bulunduğu için commit atarken asla `git add -A` / `git commit -a` kullanılmamalı, yalnızca ilgili dosyalar stage edilmelidir.
