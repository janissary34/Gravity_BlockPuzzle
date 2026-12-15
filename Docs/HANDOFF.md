# Devir Dokümanı (Claude Code Handoff)

Bu dosya, projenin mevcut durumunu, test altyapısını ve Aşama 5–9 (Solver) hazırlığını başka bir kodlama ajanına eksiksiz devretmek için hazırlanmıştır. Doğrulanamayan veya incelenmemiş noktalar tahmin yürütülmeden **"bilinmiyor"** olarak işaretlenmiştir.

---

## 1. GENEL

### Git ve Çalışma Dizini Durumu
* **Çalışma branch'i:** `main`
* **Son commit (`HEAD`):** `a86911b705674b751ebc6a828f4060f3ea8b4c3f` (`chore(tools): add Unity batchmode test runner script`)
* **Uzak depo durumu:** `origin/main` -> `c14a34450` (`Aşama 4 tamam`). Yerel `main`, bu devir commit'i öncesi `origin/main`'in **3 commit önünde** (`980354c78`, `beedb06e3`, `a86911b70`).
* **`git status` temiz mi?** **Hayır.** Çalışma dizininde şu 3 değiştirilmiş dosya bekliyor:
  * `M Assets/.DS_Store` (macOS Finder metadata'sı — commit'e katılmamalı)
  * `M Assets/Levels/Campaign/Level57.asset` (commit'lenmemiş level düzenlemesi; nedeni bu oturumda **bilinmiyor**)
  * `M Assets/Tests/Editor/CombinedBlockGravityAndShredderTests.cs` (`QueuedPieceUnderObstacle_Level25Scenario_StaysOnGridAndNeverPenetratesObstacleAbove` adlı yeni bir EditMode testi içeriyor, henüz commit'lenmedi)

### Unity Sürümü ve Test Çalıştırma
* **Unity sürümü:** `2022.3.62f2` (`2022.3.62f2 (7670c08855a9)` — `ProjectSettings/ProjectVersion.txt`)
* **Unity kurulum yolu:** `/Applications/Unity/Hub/Editor/2022.3.62f2/Unity.app/Contents/MacOS/Unity`
* **Test script'i:** `Tools/run_unity_tests.sh`
* **Tam komut:**
  ```bash
  ./Tools/run_unity_tests.sh
  ```
  * Script varsayılan olarak `XDG_CACHE_HOME="${XDG_CACHE_HOME:-$HOME/Library/Caches}"` ayarlar (macOS ortamlarında `Bee.Stevedore` önbellek çıkarımı hatasını önlemek için gerekir), sırayla `EditMode` ve `PlayMode` testlerini `-batchmode -nographics -runTests` ile koşturur, XML/log çıktılarını `/tmp/gravity_unity_tests/` altına yazar ve derleme veya test hatasında sıfır dışı çıkış kodu döner.
  * **Önemli not:** `Tools/run_unity_tests.sh` yalnızca `bash -n` sözdizimi kontrolünden geçirilmiştir; script'in kendisi üzerinden tam bir uçtan uca koşu **henüz çalıştırılmamıştır** (aşağıdaki son test sonuçları doğrudan `Unity -runTests` batchmode çağrılarından alınmıştır).
* **Batchmode için Unity Editor kapalı olmalı mı?** **Evet.** Aynı `-projectPath` üzerinde masaüstü Unity Editor açıkken ikinci bir Unity batchmode süreci proje kilidi nedeniyle çalıştırılamaz. (Bu devir hazırlanırken `Temp/UnityLockfile` `Dec 15 12:24` zaman damgalıydı; aktif masaüstü Editor sürecinin o anda gerçekten açık olup olmadığı süreç tablosuyla kontrol edilmediğinden **bilinmiyor** — çalıştırmadan önce Editor'ün kapalı olduğu teyit edilmelidir.)

### Son Test Sonuçları
Son doğrulanmış test koşusu **`c14a34450` (`Aşama 4 tamam`)** üzerindendir; sonrasında `CombinedBlockGravityAndShredderTests.cs` ve `Level57.asset` değiştiği için mevcut kirli çalışma dizini üzerinde **henüz yeni test koşusu yapılmamıştır**.
* **EditMode (`c14a34450`):** **230 / 237 geçti**, **7 kaldı**
  * `DragSimulationTests`: **7 / 7 geçti**
  * `CorePurityTests`: **1 / 1 geçti**
* **PlayMode (`c14a34450`):** **53 / 54 geçti**, **1 kaldı**
  * `FineGridDragStepperPlayModeTests` ve `ConcurrentDragAndGravityPlayModeTests` dahil tüm sürükleme/yerçekimi PlayMode testleri **geçti**.

#### Bilinen / Ertelenen Kırık Testler (Dokunulmamalı) ve Nedenleri
1. `FeatureMilestoneTests.GetFeatureTargetNameForLevel_ReturnsExpectedSlotAndKind` (3 test: Level 47 `Elevator`, Level 64 `KeyLock`, Level 81 `RopeBlock`) ve `FeatureMilestoneTests.LevelSequence_ContainsExpectedFeatureIntroductionLevels` (Level 47 Elevator):
   * **Nedeni:** Kullanıcı yeni kampanya levelları eklerken tanıtım milestone/dizi eşleşmeleri geçici olarak uyumsuz durumda; kullanıcı bu testleri sonraya erteledi.
2. `BombPresentationTests.IceCountdown_WaitsUntilMapExitedPieceReachesShredder`:
   * **Nedeni:** Kesin kök nedeni incelenmedi (**bilinmiyor**); Aşama 3a'da sayaçların `MapExit` anına taşınması sonrası kalan sunum/sayaç beklentisi uyumsuzluğuyla ilgili önceki aşamalardan kalma kırık (Aşama 4 dışı).
3. `BombPresentationTests.HammerHitOnLock_TargetsLockBadgeCenter_AndSplitsLockInTwoHalves`:
   * **Nedeni:** Önceki değişikliklerden kalan kırık; kesin kök nedeni bu oturumda incelenmedi (**bilinmiyor**).
4. `RopeBlockTests.LockedTapUnlockSources_ExcludeFrozenAndRevealContainedScissorsAndKeys`:
   * **Nedeni:** Önceki değişikliklerden kalan kırık; kesin kök nedeni bu oturumda incelenmedi (**bilinmiyor**).
5. `FrozenShredderPlayModeTests.FrozenWheel_DoesNotRotate_AndPoolReturnClearsFrozenState`:
   * **Nedeni:** `-nographics` batchmode'da `10` adet `yield return null` karesi yaklaşık `1–2 ms` sürdüğü için tekerlek dönme açısı `> 0.5f` yerine `~0.35°–0.39°` ölçülüyor (headless zamanlama hassasiyeti; Aşama 4 ile ilgisiz).

### Alınan Önemli Kararlar ve Nedenleri
* **Saf C# Çekirdek Sınırı (`Assets/Scripts/Core/Simulation/`):** Tüm temel oyun kuralları (yerçekimi, harita çıkışı, seviye sonucu, sürükleme ve bırakma) `UnityEngine`, `UnityEditor`, rastgelelik (`System.Random`) ve saat (`DateTime`, `Stopwatch`, `Environment.TickCount`) API'lerinden tamamen yalıtılmıştır; bu sınır `Assets/Tests/Editor/CorePurityTests.cs` ile korunur. Nedeni: oyuncu hızı ve animasyon süresinden bağımsız deterministik oyun kuralları ve sahnesiz solver altyapısı kurmak.
* **Sabit Nokta Sürükleme Ölçeği (`FixedScale = 65536`, `AxisDeadzoneTicks = 1310`):** `DragSessionState.cs` alt-hücre birikimini fine hücrenin `1/65536`'sı tamsayı tick olarak tutar (`FineCellThresholdTicks = 65536`, `ClampedMaxRemainderTicks = 65535`, `MaxSubSteps = 256`).
  * *Değer notu:* Kullanıcı mesajında `AxisDeadzoneTicks = 1280` olarak anılsa da **kodda ve dokümanlarda geçerli olan gerçek değer `AxisDeadzoneTicks = 1310`'dur** (`0.02 * 65536 = 1310.72` köşe yuvarlama ölü bölge eşiği).
  * *Nedeni:* İlk uygulanan `1/1024` ölçeği, `subdivisions = 4` iken `0.000122u` kuantizasyon hatası üretip mevcut `FineGridDragStepperPlayModeTests` testlerindeki `±0.0001f` toleransını aştığı için `65536`'ya çıkarıldı; böylece mevcut PlayMode testleri bozulmadan tam ikili sabit nokta determinizmi korundu.
* **Görsel Öncelik ve Kural Bağımsızlığı (`ADR-010`):** Kural çekirdeği `PieceGridFallView.IsAnimating` veya tahta dışı `BlockShredder` gövdelerini beklemez. Sürükleme her zaman önceliklidir (çakışan düşüş animasyonları görsel olarak anında tamamlanır); animasyondaki bir parça yakalandığında görseli anında committed grid hücresine oturur.
* **`AGENTS.md` Bağımsız `agy` İncelemesi:** `AGENTS.md` büyük mimari değişiklikler öncesi `agy --model gemini-4-argon-high` incelemesi istese de kurulu `agy` CLI bu model kimliğini geçersiz saydı (`exit 1`, mevcut liste `Gemini 4 Neon (High)`, `Orchestrator (Argon)` vb.). Kullanıcı bu oturumda Aşama 5 için bağımsız `agy` incelemesini atlama yönünde karar verdi (`Bağımsız agy incelemesini atla ve doğrudan Aşama 5 kodlamasına geç`).

---

## 2. SOLVER BAŞLIĞI

### Aşama Durumu
* **Tamamlanan aşamalar:**
  * **Aşama 0 (`645cde0e2`):** Eksik görselli hamlede sonraki yerçekimi kuyruğunun düşmesi hatası düzeltildi.
  * **Aşama 1 (`d865d0845`):** `CorePurityTests` eklendi, kullanılmayan `GridGravityPlanner` silindi, `GridGravityMove` ayrıldı.
  * **Aşama 2 (`496fe8ae8`):** Yerçekimi saf C# çekirdeğe (`GravityResolver`) taşındı.
  * **Aşama 3a–3c:** Harita çıkışı ve yok olma sayaçları (`BoardSimulationResolver`, `MapExitResolver`, `MapExitEvent`, `IBoardRuleQueries`), kazanma/kaybetme (`BoardOutcomeResolver`), legacy fizik (`ShredderPhysicsIsland`) temizliği tamamlandı (`6744f2f80` ve öncesi).
  * **Aşama 4 (`c14a34450`):** Sürükleme ve bırakma kuralları (`DragSessionState`, `DragMoveResolver`, `ReleaseSnapResolver`) saf C#'a taşındı; EditMode/PlayMode testleri doğrulandı ve kullanıcı elle oynanış kontrolünü onayladı (*"kontrol ettim sorun yok"*).
* **Şu anki aşama:** **Aşama 5 başlangıcı — Aşama 5 henüz kodlanmadı.**
* **Aşama 5–9 Planı:** [Docs/SolverPlan.md](file:///Users/ardacelik/Documents/GitHub/Gravity_BlockPuzzle/Docs/SolverPlan.md) (`980354c78` ile oluşturuldu, `beedb06e3` ile kesinleşen kullanıcı kararlarıyla güncellendi). **Plan ve tüm tasarım kararları kullanıcı tarafından onaylanmıştır.**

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
   * **Shredder Şeritleri ve `exitWidth`:** Tüm aktif tahta sütunları (`0..FineColumns-1`) shredder kabul edilir (`Obstacle`/pasif hücreler `MapExitResolver` tarafından zaten engellenir; `exitWidth` yalnız görsel/fizik çerçeve içindir). Şu an yeni levellere buzlu shredder konması planlanmasa da mevcut kod uyumu için `FrozenShredder` desteği çekirdekte tutulacaktır.

### Açık Sorular / Riskler
* **Tasarım kararı anlamında açık soru yok** (plan bölümündeki 6 sorunun tamamı kullanıcı tarafından yanıtlandı ve `Docs/SolverPlan.md`'ye işlendi).
* **Devralan ajanın kullanıcıyla/kodla netleştirmesi gereken açık çalışma noktaları:**
  1. Çalışma dizinindeki `Assets/Tests/Editor/CombinedBlockGravityAndShredderTests.cs` (`QueuedPieceUnderObstacle_Level25Scenario_StaysOnGridAndNeverPenetratesObstacleAbove`) ve `Assets/Levels/Campaign/Level57.asset` değişikliklerinin Aşama 5 öncesi ayrı commit'lenip commit'lenmeyeceği veya geri alınıp alınmayacağı şu an **bilinmiyor** (kullanıcıya sorulmalı).
  2. `Tools/run_unity_tests.sh` betiğinin gerçek Unity koşusunda davranışı (özellikle bilinen kırık testler varken exit code ve çıktı akışı) henüz denenmedi.
  3. `AGENTS.md` içindeki `agy --model gemini-4-argon-high` kuralının sonraki aşamalarda güncellenip güncellenmeyeceği (devir sonrası bu oturumda Aşama 5 için atlama onayı verilmişti) kullanıcıyla netleştirilebilir.
  4. `RevealAreaCoordinator` içindeki `ADR-003` kısmi kutu açılma mantığının saf C# `HeadlessBoardRuleQueries`'e birebir taşınmasında parite sapması en kritik teknik risktir (Aşama 5 sonunda gerçek levellerle parite testi şarttır).

### İlgili Dosyalar
* **`Assets/Scripts/Core/Simulation/` altındaki tüm dosyalar:**
  * `Assets/Scripts/Core/Simulation/BoardOutcomeResolver.cs`
  * `Assets/Scripts/Core/Simulation/BoardSimulationResolver.cs`
  * `Assets/Scripts/Core/Simulation/DragMoveResolver.cs`
  * `Assets/Scripts/Core/Simulation/DragSessionState.cs`
  * `Assets/Scripts/Core/Simulation/GravityResolver.cs`
  * `Assets/Scripts/Core/Simulation/IBoardRuleQueries.cs`
  * `Assets/Scripts/Core/Simulation/MapExitEvent.cs`
  * `Assets/Scripts/Core/Simulation/MapExitResolver.cs`
  * `Assets/Scripts/Core/Simulation/ReleaseSnapResolver.cs`
* **Çekirdek saflık ve test/araç dosyaları:**
  * `Assets/Tests/Editor/CorePurityTests.cs`
  * `Assets/Tests/Editor/DragSimulationTests.cs`
  * `Tools/run_unity_tests.sh`
* **Mimari ve spesifikasyon dokümanları:**
  * `Docs/SolverPlan.md`
  * `Docs/Decisions/ADR-010-deterministic-simulation-core.md`
  * `Docs/Architecture.md`
  * `LEVEL_DESIGN_SPEC.md`
