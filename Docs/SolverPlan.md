# Aşama 5–9 Planı: Saf C# Çözücü (Solver) ve Toplu Seviye Doğrulama

> [!NOTE]
> Bu doküman yalnızca **tasarım ve uygulama planıdır**. Kod değişikliği içermez; aşağıdaki açık tasarım kararları onaylandıktan sonra Aşama 5'ten başlanacaktır.

---

## 1. Kapsam ve Önkoşullar (Aşama 1–4 Üzerine)

Aşama 1–4 ile temel kurallar `Assets/Scripts/Core/Simulation` altında saf C# katmanına taşındı:
- **Yerçekimi & Harita Çıkışı:** `BoardSimulationResolver`, `GravityResolver`, `MapExitResolver`, `MapExitEvent`
- **Sonuç Değerlendirme:** `BoardOutcomeResolver`
- **Sürükleme & Bırakma:** `DragSessionState`, `DragMoveResolver`, `ReleaseSnapResolver`
- **Saflık Güvencesi:** `Tests/Editor/CorePurityTests.cs` (`Core/Simulation` altında `UnityEngine`, `UnityEditor`, rastgelelik ve saat API'si yasak)

Ancak **çözücünün (solver) sahnesiz çalışabilmesi için** bugün `PrototypeBoard` ve Unity bağımlı koordinatörlerde (`RevealAreaCoordinator`, `KeyLockCoordinator`, `RopeScissorCoordinator`, `FrozenShredderCoordinator`, `PuzzlePiece`, `GravityLevelRuntime`) tutulan modifier/reveal kurallarının ve seviye derlemesinin de `Core/Simulation` içine taşınması gerekir.

---

## 2. Aşama Planı (Aşama 5–9)

### Aşama 5 — Saf C# Modifier & Reveal Simülasyonu + Sahnesiz Seviye Derleme
* **Amaç:** `GravityLevelDefinition` verisinden sahne objesi (`GameObject`, `Rigidbody2D`, `Collider2D`, `LevelRuntimeRoot`) açmadan birebir simüle edilebilir bir başlangıç tahtası üretmek ve tüm modifier/reveal kurallarını `Core/Simulation` içinde çalıştırmak.
* **Girdi:**
  * `GravityLevelDefinition` (yalnızca giriş dönüştürücüsünde okunur; çekirdek `UnityEngine` görmez),
  * Mevcut `LevelBoardSnapshotBuilder` mantığı, `IBoardRuleQueries` sözleşmesi,
  * Mevcut koordinatör kuralları (`FrozenShredderCoordinator`, `KeyLockCoordinator`, `RopeScissorCoordinator`, `RevealAreaCoordinator`, `PieceJointGraph`).
* **Çıktı:**
  1. **Saf Seviye Tanımı (Level Compiler Adaptörü — `Core/Grid` veya `Level` köprüsü):** `GravityLevelDefinition` içindeki `boardColumns`, `boardRows`, `subdivisions`, `inactiveBoardCells`, `inactiveFineCells`, `obstacles`, `pieces`, `joints`, `boxes`, `elevators`, `frozenShredderSections` verilerini düz C# `HeadlessLevelData` yapısına çevirir (`ADR-002` gereği `GravityLevelDefinition` tek kaynak olduğundan sahneden ek geometri okunmaz).
  2. **Saf Durum & Kural Motoru (`Core/Simulation`):**
     - `SimulationBoardState`: `GravityBoardGrid`, aktif `PieceModel` listesi, `PieceJointGraph`, `DestroyedPieceCount`, kutu/asansör/donmuş shredder/anahtar/makas durumları.
     - `HeadlessBoardRuleQueries : IBoardRuleQueries`: Mevcut `PrototypeBoard` kurallarının sahnesiz saf C# karşılığı (Ice, Key/Lock, Rope/Scissor, Box kısmi/tam açılma ve kutu içi sürükleme kısıtı, Elevator boşalma kontrolü, FrozenShredder sütun kilidi, Shredder şerit kontrolü).
  3. **Mevcut `PrototypeBoard` ile Parite Köprüsü:** Mevcut oynanışın davranışını bozmadan ortak mantığı tek kaynağa çekme hazırlığı.
* **"Bitti" Kriteri:**
  - `CorePurityTests` yeşil (tüm yeni `Core/Simulation` dosyaları `UnityEngine`'siz).
  - Kampanyadaki gerçek leveller sahnesiz yüklenip başlangıç grid doluluğu, engel maskesi, parça sayıları, reveal alanları ve joint grupları `PrototypeBoard` başlangıç durumuyla birebir doğrulanan EditMode parite testleri yeşil.

---

### Aşama 6 — Çözücü Durum Temsili (`SolverState`), Klonlama ve Kanonik Eşitlik/Hash
* **Amaç:** Arama motorunun dalları birbirinden bağımsız ilerletip tekrar eden tahta durumlarını (`visited` kümesi) çarpışma olmadan hızla eleyebilmesi.
* **Girdi:** Aşama 5 `SimulationBoardState` ve `HeadlessLevelData`.
* **Çıktı (`Core/Simulation/Solver/`):**
  - `SolverState`: Statik level tanımını (`HeadlessLevelData`) salt-okunur referansla paylaşır; yalnızca değişen çalışma anı alanlarını kompakt biçimde kopyalar.
  - `SolverStateComparer` (`IEqualityComparer<SolverState>`): Sıfır-alloc kanonik **64-bit hash** (ör. deterministik Zobrist / FNV-1a karışımı) + birebir alan karşılaştırmalı `Equals`.
  - Sıfır-kural-kaybı kopyalama / havuzlu `SolverStatePool` (düğüm genişletirken GC baskısını düşürmek için preallocated grid/dizi tamponları).
* **"Bitti" Kriteri:**
  - Klonlanan durum mutasyonlarının kaynak durumu etkilemediği, simetrik/aynı durumların eşit hash ve `Equals == true` verdiği, farklı sayaç/reveal/kilit/anchor durumlarının ayırt edildiği EditMode testleri yeşil.
  - `CorePurityTests` yeşil.

---

### Aşama 7 — Hamle Tanımı ve Makro Hamle Üretici (`SolverMoveGenerator`)
* **Amaç:** Arama uzayını fine-cell seviyesinde patlatmadan, gerçek oyuncunun `DragMoveResolver` + `ReleaseSnapResolver` + `BoardSimulationResolver` kurallarıyla yapabildiği tüm yasal hamleleri deterministik olarak üretmek ve yürütmek.
* **Girdi:** `SolverState`, `HeadlessLevelData`, `DragMoveResolver`, `ReleaseSnapResolver`, `BoardSimulationResolver`, `BoardOutcomeResolver`.
* **Çıktı (`Core/Simulation/Solver/`):**
  - `SolverMove` (`PieceId`, `TargetAnchor`, opsiyonel adım izi / tür).
  - `SolverMoveGenerator`:
    1. Oynanabilir durumdaki (`Placed`) her bağımsız parça veya `PieceJointGraph` bileşeni için etkileşim kilidi kontrolü (`Ice`, `Lock`, `Rope`, `Box içi sürükleme kuralı`).
    2. Parçanın mevcut konumundan `DragMoveResolver.CanMoveSelectionBy` kurallarına göre fine-grid üzerinde ulaşılabilir tüm **kanonik** hedefleri (`Anchor % subdivisions == 0`, başlangıç konumu hariç) toplayan dahili erişilebilirlik taraması (küçük dahili fine-BFS).
    3. Seçilen hedefi `DragMoveResolver` + `ReleaseSnapResolver.TryCommitCanonicalSnapRelease` + `BoardSimulationResolver.ResolveToRest` + `BoardOutcomeResolver.Evaluate` zincirinden geçirerek deterministik ardıl durumu (`NextState`, `Outcome`) üretme.
* **"Bitti" Kriteri:**
  - 1 blokluk koridor geçişi (beveling), duvar arkasından ışınlanmayı reddetme, birleşik grup taşıma, sürükleyip shredder ağzına bırakınca zincirleme çıkış/yerçekimi/reveal tetiklenmesi senaryolarında gerçek kontrolcü simülasyonu ile birebir eşleşen EditMode testleri yeşil.

---

### Aşama 8 — Arama Motoru (`LevelSolver`, Heuristikler ve Bütçe)
* **Amaç:** Verilen seviyenin çözülebilir olup olmadığını, bulunabilen en kısa/iyi çözüm dizisini ve seviye zorluk metriklerini deterministik düğüm/süre bütçesi içinde hesaplamak.
* **Girdi:** Başlangıç `SolverState`, `SolverMoveGenerator`, `SolverBudget` (`MaxVisitedNodes`, `MaxDepth`, `MaxMillisWait` / iptal bayrağı).
* **Çıktı (`Core/Simulation/Solver/`):**
  - `LevelSolver.Solve(HeadlessLevelData, SolverOptions, CancellationToken / budget)`:
    - İki modlu veya aşamalı arama (bütçe ve karar bölümüne bağlı: küçük/orta levellerde kesin en kısa hamle için **BFS**, büyük uzaylarda **A\* / Best-First**).
    - `SolveReport`: `SolveStatus` (`Solved`, `UnsolvableExhausted`, `BudgetExceeded`, `InvalidLevel`), `BestMoves` (`IReadOnlyList<SolverMove>`), `VisitedCount`, `ExpandedCount`, `MaxFrontierSize`, ortalama dallanma faktörü, çıkmaz (`dead-end`) dal oranı, ilk çözüm derinliği, süre/bomba marjı uyarıları.
    - Replay doğrulama testi: Üretilen `BestMoves` listesi sıfırdan `DragMoveResolver` + `ReleaseSnapResolver` + `BoardSimulationResolver` ile tek tek oynatıldığında `BoardOutcomeKind.Completed` / `LogicallyWonPendingPresentation` elde edilmeli.
* **"Bitti" Kriteri:**
  - Basit, kilitli/ipli, kutulu, asansörlü, birleşik bloklu, donmuş shredder'lı ve bilerek çözümsüz kurgulanmış test levellerinde doğru `SolveStatus` + doğrulanabilir replay üreten EditMode testleri yeşil.

---

### Aşama 9 — Editor Toplu Doğrulama Aracı (`LevelSolverWindow` / Batch Validator)
* **Amaç:** Tasarımcının Unity Editor üzerinden tek level'ı veya tüm `LevelSequence` (`1..99`) listesini sahneye girmeden doğrulaması, çözülemeyen veya aşırı dar boğazlı levelleri raporlaması.
* **Girdi:** Seçili `GravityLevelDefinition` veya `GravityLevelSequence` + `LevelSolver`.
* **Çıktı (`Assets/Scripts/Editor/`):**
  - Menü öğesi ve `EditorWindow`: Tek level çözüm önizleme (adım listesi: hangi parça hangi kanonik hücreye bırakılır), toplu `LevelSequence` tarama tablosu ve CSV/özet dışa aktarım, zorluk metrikleri (min hamle, dallanma, süre/bomba riski).
  - Runtime oyun koduna dokunmaz; `Core/Simulation` saflığını ihlal etmez.
* **"Bitti" Kriteri:**
  - Editör penceresi/servisi EditMode testleriyle tüm kampanya levelleri üzerinde istisnasız/hatasız çalışır (`CorePurityTests` + EditMode + PlayMode yeşil; mevcut bilinen kırık testlere dokunulmaz).

---

## 3. Durum Temsili ve Kanonik Eşitlik / Hash Kuralı (`Core/Simulation`, `UnityEngine` Yok)

### A. Değişmez Statik Veri (`HeadlessLevelData`)
Arama boyunca **kopyalanmaz**, salt-okunur referansla paylaşılır:
- `BoardColumns`, `BoardRows`, `Subdivisions`, `FineColumns`, `FineRows`
- Kalıcı `Blocked` haritası (`obstacles`, `inactiveBoardCells`, `inactiveFineCells`)
- Aktif shredder ince sütun aralığı (`0..FineColumns - 1`, `IsInsideShredderLane` kurallarıyla)
- Tüm parçaların statik metadata dizisi (indeks = `PieceSlot`, her slotta `PieceId`, `LocalCells`, `PivotOffset`, `PieceSpecialBlockType`, `FrozenMoveCount`, `BombTimerSeconds`, `LockKeyIndex`, `RopeScissorIndices[]`)
- Başlangıç `Joint` tanımları (`JointSlot -> (PieceA, PieceB, BlockA, BlockB)`)
- `Box` ve `Elevator` statik tanımları (`Bounds`, `TargetCount`, içerik parça slotları)
- `FrozenShredder` bölüm aralıkları (`StartColumn`, `EndColumnExclusive`, başlangıç sayacı)

### B. Değişken Düğüm Durumu (`SolverState`)
Yalnızca kopyalanacak en küçük veri tutulur:
1. **`GridCells`**: Dinamik doluluk tamponu (`FineColumns * FineRows` — tipik `20 x 28 = 560` hücre, statik `Blocked` hücreler değişmez; yalnız `OccupantId` veya küçük `short/byte` slot indisi).
2. **`PieceAnchorsX / Y` ve `PieceStates`**: Sabit uzunluklu diziler (tahta parçaları + reveal ile eklenebilecek maksimum parça slotu kadar; `Spawned`, `Placed`, `Dragging`, `OpenFreefall/Despawned` benzeri durum). *(Not: Bir parçanın mevcut `Reveal` sırası ve `HasLeftBox` bayrağı da bit/enum ile slotta tutulur.)*
3. **`ActiveJointMask`**: Bitmask / `ulong` (`<= 64` joint için tek 64-bit tam sayı; daha fazlaysa küçük sabit dizi) — `MapExit` sırasında kopan bağlar sıfırlanır.
4. **`DestroyedPieceCount`**: `ushort` — Ice sayaçları buradan türetilir.
5. **`FrozenShredderRemaining[]`**: Bölüm başına `byte/ushort` kalan sayaç dizisi.
6. **`BoxRemaining[]` + `BoxUnlocked/ExitedMask`**: Her kutu için kalan sayaç, açılma durumu ve kutu içi parçaların kutudan çıkış (`HasLeftBox`) bayrakları.
7. **`ElevatorUnlockedMask`**: Asansörlerin açılma bitmask'i (`ulong`).
8. **`ConsumedKeyMask` & `ConsumedScissorMask`**: Eşlenmiş anahtar ve makas kimlikleri için sıralı bitmask (`ulong[]`).

### C. Kanonik Eşitlik ve Hash Kuralı
- İki `SolverState` yalnızca şu tüm değerler özdeşse **eşittir**:
  - Tüm parça slotlarının `(State, AnchorX, AnchorY, HasLeftBox)` değerleri (`Despawned` ve henüz spawn olmamış içerik parçaları kanonik olarak sabit `Anchor = (0,0)` kabul edilir ki sahte farklılık üretmesin),
  - `ActiveJointMask`,
  - Kalan aktif veya kutudaki en yüksek çözülmemiş Ice eşiği dikkate alınarak `DestroyedPieceCount` (tüm Ice'lar çözüldüyse ve açılmamış Box yoksa bu sayacın artması artık kural değiştirmez — ancak ilk sürümde güvenli olması için doğrudan `DestroyedPieceCount` veya `ClampedDestroyedCount` kullanılır),
  - `FrozenShredderRemaining[]`, `BoxRemaining[]`, `ElevatorUnlockedMask`, `ConsumedKeyMask`, `ConsumedScissorMask`.
- **Hash Fonksiyonu:** 64-bit splitmix/FNV-1a/Zobrist deterministik karma; `GetHashCode()` yalnızca `Int32` döndürse de `Equals` tam alan eşitliğini doğrular. `UnityEngine`, `System.Random` veya bellek adresi (`RuntimeHelpers`) kesinlikle kullanılmaz.

---

## 4. Hamle Tanımı ve `DragMoveResolver` / `ReleaseSnapResolver` Bağlantısı

### Neden "Kanonik Parça Bırakma (`PieceId`, `TargetCanonicalAnchor`)" Seviyesi?
* **1 fine-cell adım düzeyi** (`±1` fine cell): Tek sürüklemeyi `4–24` düğüme böler; arama derinliği `10x` büyür ve aynı sürükleme yolu farklı adım sıralarıyla milyonlarca gereksiz permutasyon üretir.
* **Alt-hücre tick düzeyi (`1/65536`)**: Sınırsız/aşırı dallanma yaratır; oyun kuralı sadece kanonik bırakma sonrası durumu önemsediği için çözücüde anlamsızdır.
* **Seçilen: Kanonik Hedef Bırakma (`PieceId` → `TargetCanonicalAnchor`)**: Oyuncunun bir parçayı tutup ekranda gezdirdikten sonra legal bir kanonik hücreye (`Anchor % subdivisions == 0`) bırakması **1 hamledir**.

### Determinizm ve `DragMoveResolver` + `ReleaseSnapResolver` Kullanımı
1. **Aday Keşfi (Ulaşılabilirlik Alt-Araması):**
   - `Placed` durumundaki parça/grup için başlangıç `Anchor`'ından iç küçük bir **fine-grid BFS** çalıştırılır.
   - Her adımda **oyunun kendi kuralı** olan `DragMoveResolver.CanMoveSelectionBy` (grid çakışması + `HeadlessBoardRuleQueries.CanMovePiece` — yani Box/Elevator alan kilidi ve aktif kural kontrolleri) sorgulanır.
   - Ziyaret edilen tüm **kanonik** (`Anchor % subdivisions == 0`) hedefler + o hedefe giden ortogonal adım yolu kaydedilir (başlangıç konumu hariç — "hiç kıpırdamama" hamle üretmez).
2. **Gerçek Çekirdek Üzerinden Yürütme ve Doğrulama:**
   - Seçilen `TargetCanonicalAnchor` için parça `Dragging`'e alınır.
   - Parça fine-grid yolu boyunca `DragMoveResolver.TryApplyDragDeltaFixed` (`FixedScale = 65536` sabit nokta adımlarıyla; köşe girişi gerekiyorsa eksen adımlarıyla) hedefe yürütülür veya `DragMoveResolver.CanTraverseGroupTo` doğrulanır.
   - `ReleaseSnapResolver.TryCommitCanonicalSnapRelease` ile bırakma (`Placed` + kanonik kilit) commit edilir (geçici engel varsa `TryResettlePendingCanonical` kuralları geçerlidir).
   - Ardından `BoardSimulationResolver.ResolveToRest` (yerçekimi + harita çıkışı + sayaçlar + reveal açılımları kararlı hale gelene kadar) ve `BoardOutcomeResolver.Evaluate` çağrılır.
   - *Önemli budama:* Bırakma + `ResolveToRest` sonucunda **tahta durumu hiç değişmediyse** (`Equals(prevState)` — ör. kanonik noktaya çekip hemen yerçekimiyle eski yerine düşen anlamsız hamle), o dal anında budanır (`visited` zaten yakalar).

---

## 5. Arama Yöntemi, Durum Uzayı Tahmini, Bellek ve Süre Bütçesi

### Arama Stratejisi
* **Temel Yöntem:** İki katmanlı yapı:
  1. **Kesin En Kısa Yol Modu (BFS / Tekdüze Maliyet):** Her kanonik bırakma maliyet `1`. Küçük ve orta seviyelerde kesin minimum hamle sayısını ve alternatif çözüm sayısını / tuzak oranını bulur.
  2. **Heuristik Öncelikli Arama (A\* / Greedy Best-First Fallback):** Büyük tahtalarda BFS bütçeye yaklaşırsa veya büyük levellerde `f(s) = g(s) + w * h(s)` ile devam eder (`h(s)`: kalan parça sayısı + kapalı kutu/asansör alt sınırı + kalan donmuş/kilitli engel ağırlığı).
  *(Not: Birden fazla parça tek yerçekimi/çıkış zincirinde aynı hamlede yok olabildiği için `h(s) = ceil(kalan parça / maxTekHamleZinciri)` değilse sıkı A\* "en kısa" garantisi vermez; kesin en kısa yol ancak `h = 0` yani **BFS** veya güvenli alt sınırla garantilenir — bkz. Açık Karar #4.)*

### Durum Uzayı Tahmini (`GravityLevelDefinition` verilerine göre)
* Kampanya tahtaları tipik `3–8` sütun × `3–10` satır (yaklaşık `15–60` kanonik hücre), `6–25` parça.
* Durum başına ortalama yasal hamle sayısı (dallanma faktörü $B$): Tipik tahtada aynı anda `3–10` hareketli parça × ortalama `2–6` kanonik konum ≈ **$B \approx 8\text{–}30$** (kilitli, kutulu, sıkışık parçalarda daha düşük; çok boş tahtada biraz daha yüksek).
* Ortalama çözüm derinliği ($D$): **$4\text{–}20$ hamle**.
* Tekrarlı durumlar (parçaların yer değiştirme sırasından doğan elmas grafikleri) `visited` hash kümesiyle elenir; `BoardSimulationResolver` tek hamle sonunda tüm yerçekimi+çıkış kaskadını otomatik tükettiği için ara boş düşüş durumları arama ağacına hiç girmez.

### Bellek ve Süre Sınırı
* **Kişiselleştirilebilir `SolverBudget`:**
  - Varsayılan tek level düğüm bütçesi: `MaxVisitedStates = 150_000` (veya `250_000`).
  - Bellek tahmini: Kompakt `SolverState` (`~500–800 byte` grid+dizi) × `150_000` düğüm ≈ **~75–120 MB** tepe bellek (GC'yi zorlamamak için açıkta kalmayan yalnızca durum imzaları veya kompakt struct/pool tutulur; ebeveyn izi sadece `(ParentIndex, Move)` tuple listesi olarak `~16 byte/düğüm` = `2.4 MB`!).
  - Editor UI güvenlik süresi: Tek level `5–10 saniye` (iptal edilebilir); 99 level toplu doğrulama için deterministik düğüm limiti + opsiyonel arka plan paralel koşu. *(Not: Çekirdek saat kullanmaz; zaman limiti yalnızca dış Editor/test çalıştırıcı sarmalayıcısında `Stopwatch`/`CancellationToken` ile uygulanır.)*

---

## 6. Mekaniklerin Solver Durumundaki Temsili

| Mekanik | Solver Durumunda Temsili ve Kuralı |
| :--- | :--- |
| **Ice (`frozenMoveCount` > 0)** | Parçanın başlangıç eşiği `HeadlessLevelData`'da statik tutulur. `DestroyedPieceCount < frozenMoveCount` iken parça kilitlidir (`IsMovementLocked`). Her `MapExit` olayında `DestroyedPieceCount` 1 artar. *(Box/Elevator içinden sonradan doğan buzlu parçalar da `HeadlessLevelData` gereği mevcut `DestroyedPieceCount`'u miras alır — eşik dolmuşsa çözülmüş doğar.)* |
| **Frozen Shredder** | Her `FrozenShredderSectionDefinition` için `FrozenShredderRemaining[i]` sayacı. İlgili `StartColumn..EndColumnExclusive` sütunlarında `Remaining > 0` ise `IsShredderFineColumnFrozen == true` ve çıkış engellenir. Her `MapExit` tüm bölümlerin sayacını 1 düşürür. |
| **Box (`RevealAreaKind.Box`)** | Her kutu için `BoxRemaining[i]` ve her içerik parçası için `BoxContentStatus` (`Hidden`, `ActivatedInsideBox`, `ExitedBox`). `CanMovePiece` kapalı/kısmen açık kutu alanına dışarıdan girişi reddeder ve `HasLeftBox` olan parçayı geri sokmaz. `ADR-003` satır açılma eşiği `1 - BoxRemaining / Target` üzerinden `subdivisions` katlarına kuantize edilerek içerik parçalar (veya birleşik grubun tamamı açılmışsa tüm grup) `Placed` duruma eklenir. Altında `Blocked` olmayan kutu içi parça sürüklenemez (`CanBeginInteraction == false`), yalnızca `GravityResolver` ile düşer. |
| **Elevator (`RevealAreaKind.Elevator`)** | Her asansör için `IsUnlocked` biti. `bounds` içinde hiçbir aktif parça kalmadığında ve kesişen açılmamış bir Box kalmadığında kalıcı açılır ve içindeki parçalar `Placed` olarak yerleştirilir (o ana kadar dışarıdan alana girilemez). |
| **Key / Lock (`Key`, `Lock`)** | `ConsumedKeyMask` bitmask'i. `Key` parçası `MapExit` yaptığında ilgili key bit'i hemen işaretlenir. Sahadaki veya sonradan kutudan çıkan bağlı `Lock` parçaları bu bit set ise kilitsiz olur (böylece `GravityResolver` sonraki kaskad adımında hemen düşürebilir — bkz. Açık Karar #3). |
| **Scissor / Rope (`Scissor`, `Rope`)** | `ConsumedScissorMask` bitmask'i (Rope başına en fazla `MaxRopeScissorCount = 10` id). İlgili `Scissor` parçası `MapExit` yaptığında bit set olur; Rope'un tüm makas bitleri set olduğunda ip kilidi kalkar. |
| **Combined Blocks (`Joints`)** | `ActiveJointMask` ile bağlı bileşenler. Bileşenin herhangi bir üyesi kilitli (`Ice`/`Lock`/`Rope`) veya kutuda sürükleme dışıysa tüm grup hareket edemez/düşemez. `ADR-008` gereği gruptan bir üye shredder çıkış koşulunu sağlarsa `BoardSimulationResolver` onun bağlarını koparıp çıkarır (`ActiveJointMask` güncellenir), kalan parçalar tahtada devam eder. |
| **Bomb (`bombTimerSeconds`)** | Saniye bazlı geri sayım arama determinizmine sokulmaz (`UnityEngine`/gerçek saat yok). Ancak `BoardOutcomeResolver`'daki kural geçerlidir: bomba **yalnızca** shredder (`MapExit`) ile güvenli çıkabilir; başka yolla yok edilmesi yasaktır. Çözüm bulunduktan sonra bombanın çıkış hamle sırası + `bombTimerSeconds` bilgisi tasarımcıya "risk/sıkışıklık uyarısı" olarak raporlanır (bkz. Açık Karar #2). |
| **Level Süresi & Revive** | `TimeLimit` ve `TryResumeAfterTimerExpiry` (revive) arama uzayına girmez. Çözüm sonrası minimum hamle sayısı ve `TimeLimit` üzerinden tahminî süre yeterlilik uyarısı raporlanır. |

---

## 7. Riskler ve Açık Tasarım Kararları

### Başlıca Teknik Riskler
1. **Parite Sapması (`RevealAreaCoordinator` & `PrototypeBoard`):** Kutu içi kısmi açılma (`ADR-003`), birleşik blok parçalanması ve asansör sırası saf C# çekirdeğe birebir taşınmazsa solver'ın "çözülebilir" dediği level oyunda farklı davranabilir. **Önlem:** Aşama 5 sonunda seçili tüm karmaşık campaign levellerinde `HeadlessBoardRuleQueries` ile `PrototypeBoard` başlangıç ve adım parite testleri.
2. **Durum Patlaması (`State Explosion`):** Çok serbest alanı ve çok parçası olan (`15+` parça) bölümlerde BFS düğüm bütçesini aşabilir. **Önlem:** `Visited` kanonik hash, yerçekimi/çıkış sonrası durumu hiç değiştirmeyen hamlelerin budanması, aynı parçanın art arda boşta gezdirilmesini önleyen budama ve büyük leveller için A\* / öncelikli kuyruk modu.
3. **Sürükleme Yolu vs Fine-BFS Farkı:** Fine-grid BFS ile bulunan bir hedefe giden çok kıvrımlı bir S-yolu, oyuncunun parmakla tek seferde kolayca sürükleyemeyeceği kadar karmaşık veya `MaxDragSubSteps = 256` sınırına takılacak kadar uzun olabilir. **Önlem:** Adım üreticisi ya bulunan yola göre makul köşe dönüşlü alt-yol uygular ya da her hamleyi `DragMoveResolver` üzerinden parça parça doğrulayarak replay güvenliğini garanti eder.
4. **Hafıza Baskısı:** `150.000+` `GravityBoardGrid` kopyası GC'yi kilitleyebilir. **Önlem:** Ziyaret edilen durumlarda tam `SolverState` değil yalnızca kompakt kanonik anahtar/hash + minimal frontier düğümü tutmak.

---

### Karar Gerektiren Sorular (Onayını Bekliyorum)

1. **Booster kapsamı:**
   Solver kampanya doğrulamasında **booster olmadan (`Hammer = 0, Rocket = 0, Timer = 0`)** çözülebilirliği mi zorunlu tutsun; yoksa yalnızca normal çözümsüz çıkan leveller için opsiyonel boosterlı ikinci bir tarama modu da olsun mu?
2. **Bomba ve level süresi kuralı:**
   Aramada `bombTimerSeconds` ve `timeLimit` mantıksal olarak serbest bırakılıp sadece rapor aşamasında *"en kısa çözüm N hamle sürüyor, bomba süresi X sn (yüksek risk uyarısı)"* şeklinde tahmin mi gösterilsin; yoksa hamle başına sabit tahmini saniye atanarak hard-fail sınırı da konsun mu?
3. **Key/Lock ve Scissor/Rope açılma anı (`MapExit` vs Görsel Varış):**
   `Key` / `Scissor` haritadan çıktığı anda (`MapExitResolver`) saf C# çekirdek kilit/ipi hemen açılmış sayılsın mı? *(Mevcut simülasyon çekirdeğinde zaten `OnPieceCommittedMapExit` tüketimi yapıyor; solver için zaman-bağımsız tek temiz seçenek budur, sadece görsel uçuş animasyonu sunumda kalır.)*
4. **Arama yöntemi tercihi (Kesin En Kısa vs Hızlı Çözüm):**
   Her levelda kesin **en az hamleli** çözümü garanti eden **BFS** (düğüm bütçesine çarparsa `BudgetExceeded` veya A\*'a geçiş) mi istersin, yoksa büyük leveller için hız adına doğrudan **A\* / heuristik öncelikli arama** mı tercih edersin?
5. **`ExitWidth` ve alt shredder şeridi:**
   Mevcut oyunda `MapExitResolver` alt kenarda `exitWidth`'e değil tüm aktif tahta genişliğine (`0..FineColumns-1`) bakıyor (`LEVEL_DESIGN_SPEC.md` §2.3). Solver'da da mevcut oyun kuralıyla birebir aynı olacak şekilde tüm aktif sütunlar shredder kabul etsin mi?
6. **Bütçe ve Editor deneyimi:**
   Varsayılan düğüm limiti (~`150.000` durum) ve 99 level toplu analiz için Unity Editor'de arka plan thread'i + progress bar yaklaşımı uygun mu?
