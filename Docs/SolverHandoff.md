# Solver Notu

Son güncelleme: 2026-12-24 · Dal: `feat/solver-phase5-headless`

Solver'ın bugünkü halini, nasıl kullanılacağını ve cevaplarının neyi kanıtlayıp neyi kanıtlamadığını anlatır. İlk tasarım `Docs/SolverPlan.md` dosyasındadır; plan ile bu not çelişirse bu not ve kod geçerlidir.

## 1. Durum

Amaç: Bir level'ın booster kullanmadan çözülüp çözülemediğini, en kısa çözümünü ve zorluk ölçülerini sahne açmadan bulmak; bütün kampanyayı Editor'den toplu taramak. Aşama 0–9 bitti.

| Aşama | İçerik | Yer |
|---|---|---|
| 0–4 | Gravity, map exit, sonuç, sürükleme ve bırakma kuralları | `Assets/Scripts/Core/Simulation` |
| 5 | Sahnesiz level yükleme; buz, kilit, ip, kutu, asansör kuralları | `Headless*` sınıfları |
| 6 | Durumu kaydetme, geri yükleme, karşılaştırma | `Solver/SolverState`, `SolverBoard` |
| 7 | Bir hamleyle ulaşılan bütün tahtalar | `Solver/SolverMoveGenerator`, `SolverSupportGraph`, `SolverMovePlayer` |
| 8 | Arama ve rapor | `Solver/LevelSolver`, `SolverGuide`, `SolverEscapeCheck`, `SolveReport` |
| 9 | Toplu tarama, CSV, pencere | `Assets/Editor/LevelSolverBatch`, `LevelSolverReportText`, `LevelSolverWindow` |

### Kullanım

`Gravity Puzzle > Level Solver`. **Scan all** `LevelSequence` sırasındaki bütün level'ları tarar, **Solve** tek level'ı çözer. Satıra tıklayınca level'ın açılış tahtası ve hamle listesi açılır (sütun ve satır sol alttan, 1'den başlar). **Export CSV** tabloyu kaydeder. Tarama arka planda çalışır, **Stop** ile durur; sahne açmaz, asset değiştirmez.

### Varyasyon üretici

`Gravity Puzzle > Level Variations`. Bir kaynak level seçilir; araç aynı zorluk etiketinde ve aynı blocker türleriyle yeni level'lar kurar. **Save as new level** seçileni ve çözümünü (`..._Solution.json`) `Assets/Levels/Generated` klasörüne kaydeder. Kampanyaya eklemek için asset `LevelSequence`'a konup `Rebuild Level Runtime Root` çalıştırılır. Kaynak ve kampanya hiç değişmez.

Kaynaktan yalnız zorluk etiketi, blocker türleri ve görünüm/ödül ayarları gelir. Gerisi bütün kampanyadan öğrenilir (`LevelDesignCatalog`): tahta boyutu benzer büyüklükteki bir level'dan, duvarlar farklı level'ların 2–4 satırlık şeritlerinden, parça şekilleri ve blocker oranları kampanyadaki sıklıklarından. "Shredder konumu" alt satırda duvarsız kalan sütunlardır.

**Keep Walls** açılırsa tahta boyutu, duvarlar, shredder açıklıkları ve Box/Elevator'ların yeri kaynaktan aynen gelir; yalnız parçalar, blocker'ların yeri ve sayaçlar yenidir. Duvarlar zaten aynı olduğu için bütün benzerlik ölçümleri bu durumda yalnız parçalara bakar (aşağıdaki diğer üç oran, toplamı 1 olacak şekilde). Sınır yine 0,35'tir.

Bir deneme (`LevelVariationFactory`) şu sırayla elenir:

1. **Tahta durur:** Üst üste binme yok; ilk hamleden önce hiçbir parça düşmez, çıkmaz, hiçbir alan açılmaz. Duvarların hapsettiği parça düzeltilir. Box ve Elevator en az %58 doludur.
2. **Bot (`ExitFirstBot`):** Açılışta tek hamleyle çıkabilen parça oranı en fazla %20. "Çıkanı hemen çıkar" oynayan bot hangi sırayı seçerse seçsin takılır. Yalnız kaynak çok kolaysa (Normal, en fazla 8 hamle, bot onu da bitiriyor) ikinci şart aranmaz.
3. **Benzerlik (`LevelFingerprint`):** Kaynağa, her kampanya level'ına, kayıtlı ve o aramada bulunan varyasyonlara benzerlik en fazla 0,35.
4. **Solver:** Süre içinde (varsayılan 20 saniye) çözemezse level elenir. Hamle sayısı kaynağınkinin 0,7–1,6 katı olmalı.
5. **Oynatma (`SolutionReplay`):** Kaydedilen adımlar, bitmiş asset'in kendi verisi üzerinde baştan oynatılır. Buz ve Box sayaçları bir kez düşüş sırasında, bir kez düşüş bittikten sonra azaltılır; ikisinde de kazanmalıdır, çünkü oyun ikisinin arasında bir anda azaltır.

Benzerlik 0–1 arasıdır ve her parçası "ortak olan / ikisinden birinde olan" oranıdır: aynı yerdeki duvarlar %35, aynı yerde aynı şekil %30, parçaların kapladığı aynı bloklar %20, şekil ve tür listesi %15. Ayna görüntüsü ve kaydırılmış kopya da denenir, en yüksek sonuç alınır. Renk, isim, sayaç ve süre sayılmaz. Elle yapılmış level çiftlerinin yalnız %1 kadarı 0,35'i geçer.

Süre, kaynağın hamle başına verdiği saniyeyle (en az 4), bomba süresi de çözümde bomba sayarken yapılan hamle sayısıyla (en az 10 saniye) hesaplanır. İkisi de elle ayarlanabilir başlangıç değeridir. İstenen sayıya ulaşılamazsa araç daha az level verir; eşik gevşetilmez. Bu filtreler level'ın eğlenceli olduğunu kanıtlamaz.

`HeadlessGameParityPlayModeTests.SavedVariation_IsWonByItsSavedSolution` klasördeki her kayıtlı çözümü gerçek Scene1'de oynatır. Kayıttan sonra elle değiştirilen level atlanır.

### Sonuçların anlamı

| Sonuç | Anlamı |
|---|---|
| Solvable | Çözüm bulundu ve sahnesiz tahtada baştan oynatılıp kazanıldı. "May not be the shortest" notu yoksa en kısa çözümdür. |
| No solution, "Certain" | Bir parça yalnız duvarlar yüzünden kesiciye hiç ulaşamaz. Zamanlamadan bağımsızdır, kesindir. |
| No solution, "Not a proof" | Bütün tahtalar denendi. Solver oyuncunun her şey durana kadar beklediğini varsaydığı için kesin kanıt değildir. |
| Unknown | Tahta bütçesi veya süre bitti. Level hakkında hiçbir şey söylemez. |
| Invalid level | Asset silinmiş, boş veya parçalar başlangıç tahtasına sığmıyor. |

Buzlu ve kutulu level'larda sonuç ayrıca "Not certain" notu alır (6. bölüm). Süre ve bomba aramayı durdurmaz; hamle başına 3 saniyeden az kalıyorsa not düşülür. Bomba süresi buz çözülünce ve parça tahtada görününce sayılmaya başlar. Oyun kutudaki bombayı kutudan çıkana veya kutu tamamen açılana kadar durdurur; rapor bu durumda biraz karamsardır.

### Aramanın çalışması

1. Duvarlar yüzünden hiç çıkamayacak parça var mı bakılır (`SolverEscapeCheck`).
2. En kısa çözüm için genişlik öncelikli arama yapılır (varsayılan 5.000 tahta).
3. Yetmezse yönlendirmeli arama herhangi bir çözüm arar (varsayılan 100.000 tahta). Sırayla iki ölçü kullanır: biri yalnız kalan parçayı sayar, öbürü (`SolverGuide`) her parçanın çıkış yolunu kapatanları da sayar. Kampanyada her biri ötekinin takıldığı level'ları çözdü. Plandaki A* gibi en iyiyi garanti etmez; bulunan çözüm sonradan kısaltılır.

Tahta bütçeleri sonucu makineden bağımsız kılar. Level başına süre sınırı (varsayılan 60 saniye) yalnız Editor'ü korur; ona takılan level'ın sonucu makineye göre değişebilir.

### Modellenmeyenler

- Oyuncunun animasyon sürerken yaptığı hamleler.
- Tek karede birkaç hücre atlayan hızlı sürükleme ve blok ızgarasının dışında bırakıp yakındaki hücreye oturtma. Solver yalnız ızgaraya oturan bırakışları dener.
- Booster'lar ve revive.

### Kampanya sonucu (2026-12-24)

Varsayılan bütçelerle, commit'lenmemiş 13 level düzenlemesi dahil, 5 thread ile yaklaşık 4 dakika sürdü. 100 sıradan 98'inin asset'i var:

| Sonuç | Level sayısı |
|---|---|
| Çözüldü, en kısa çözüm kesin | 28 |
| Çözüldü, daha kısası olabilir | 58 |
| Bilinmiyor | 12: Level28, 39, 42, 55, 57, 58, 60, 61, 67, 71, 75, 76 |
| Kesin çözümsüz | 0 |
| Asset yok | HUD 89 ve 99 (sonradan kampanya 101 level'la yeniden dizildi, boş sıra kalmadı) |

Level97 ilk taramada kesin çözümsüzdü: 3 blok genişliğindeki bir parça duvarların arasından geçemiyordu. Parça 2 bloğa indirildi, level 20 hamlede çözülüyor.

Çözülenlerin 44'ü buz veya kutu yüzünden "Not certain" notu taşır. Level28 başka bir ayarla 15 saniyede çözülmüştü; "bilinmiyor" listesi level'ların kötü olduğunu göstermez.

## 2. Okuma sırası

1. `CLAUDE.md`, `AGENTS.md` (`AGENTS.md` içindeki `agy`/Gemini incelemesi yalnız Codex içindir)
2. `Docs/SolverPlan.md`
3. `Docs/Decisions/ADR-010`, `ADR-009`, `ADR-011`, `ADR-003`, `ADR-006`
4. `Assets/Scripts/Core/Simulation/`, özellikle `IBoardRuleQueries.cs` ve `BoardSimulationResolver.cs`
5. Aynı kuralların oyundaki hali: `PrototypeBoard` (`Assets/Scripts/PrototypeBootstrap.cs`, `IBoardRuleQueries` üyeleri), `RevealAreaCoordinator`, `KeyLockCoordinator`, `RopeScissorCoordinator`, `FrozenShredderCoordinator`

`Docs/HANDOFF.md` 2026-12-15 tarihli ve bugfix bölümü eski. Oradaki `IsCellOccupiedByShredderQueue` planını **uygulama**; sorun ADR-010 ve ADR-011 ile başka yoldan çözüldü. Güncel bugfix kaydı: `Docs/BUGFIX_STATUS.md`.

## 3. İlk plan ile kod arasındaki farklar

Buz ve kutu satırlarında solver **planı** izler (karar: 6. bölüm). Diğer satırlarda "Kodda olan" sütunu esas alınır.

| Konu | Planda yazan | Kodda olan |
|---|---|---|
| Buz sayacı | Her map exit'te 1 artar | Oyunda parça **kesiciye girince** artar (`NotifyPieceDestroyed` → `AdvanceIceCountersForDestruction`), yani çıkış zinciri çözüldükten sonra. `OnPieceCommittedMapExit` içindeki anında artış yalnız `PuzzlePiece` olmayan testler içindir. `BoardSimulationResolver` sınıf yorumu da bu konuda eski. |
| Kutu içeriği | Ne zaman tahtaya girdiği belirtilmemiş | Kutu sayacı map exit'te hemen düşer. İçerik ise kapak animasyonu ilerledikçe (`HandleBoxExposure`), kalanlar açılış bitince (`CompleteBoxUnlock`) eklenir. Zincirin içinde değil, sonrasında. |
| Asansöre giriş | Açılana kadar alana girilemez | `Locked` asansör girişi **engellemez**. Yalnız `Unlocking` sırasında dışarıdan giriş yasak (`RevealAreaCoordinator.CanMovePiece`). |
| Buzlu parça türü | Yalnız `Ice` türü ima ediliyor | `frozenMoveCount > 0` olan **her tür** donar (`PuzzlePiece.UsesIceCountdown` hep `true` döner). 9 level asset'inde `Ice` olmayan türde sayaç var. |
| Asansörün değerlendirilme anı | Belirtilmemiş | `ResolveToRest` sonrasına ek olarak her sürükleme adımında ve bırakmada da değerlendirilir (`BoardOccupancyChanged`). Parça alandan çıkınca asansör daha parça eldeyken açılabilir. Aynı hedefe giden yol bu yüzden sonucu değiştirebilir. |
| Sürükleme sırasında yerçekimi | Hamle bırakıldıktan sonra tek `ResolveToRest` | Oyun, tahtayı değiştiren her sürükleme adımında yerçekimini ve çıkışları hemen çözer (`PuzzleDragController.TickUpdate`); üstteki parçalar parça daha eldeyken düşer ve yolu kapatabilir. Hamle üretici bu yüzden hamleyi adım adım çözer. |
| Asansörün açılması | Alanda aktif parça kalmayınca | Yalnız `IsOnBoard` olan ve tahtadan ayrılmayan parçalar sayılır (`c9281d36`, `cb4c8df2`). Açılmamış kutunun alanla kesişen, henüz çıkmamış içeriği de asansörü kapalı tutar. Kontrol `ResolveToRest` bittikten sonra çalışır; içerik `Unlocking` başında eklenir. |
| Combined block | ADR-008'e dayanıyor | ADR-009 + ADR-012 + ADR-013 geçerli: kesiciye değen üye önce çıkar ve bağı kopar; ortaklardan biri takılıysa hiçbir üye çıkmaz. Üyelerin arasında duran serbest parça onlarla birlikte inebiliyorsa takılma sayılmaz. |
| Çıkan parçanın ayak izi | Yok | ADR-011: oyunda gövde ayrılana kadar hücreler `Reserved`. Solver bunu bilerek yok sayar ve hücreyi hemen boş kabul eder. `IsLandingSupportedByShredder` solver'da `false` dönebilir. |
| Yol doğrulama | `CanTraverseGroupTo` ile de olabilir | Bu metot hedefe yalnız doğrudan ilerlemeyi dener. Köşeli yollarda ulaşılabilir hedefi reddeder; BFS'in bulduğu yolu adım adım uygula. |
| Level boyutu | 3–8 sütun, 6–25 parça | Yüklenebilen 98 level: 4–12 sütun, 4–15 satır, kutu/asansör içeriğiyle medyan 16, en fazla 65 parça. 22 level 25 parçayı aşıyor. En fazla 26 joint, yani 64 bitlik maske yeterli. |

## 4. Kodlarken takılacağın yerler

- **`LevelBoardSnapshotBuilder` saf değil.** `UnityEngine` kullanıyor, `Debug.LogWarning` yazıyor ve `LockUnlockedBoxes()` ile level asset'ini bellekte değiştirebiliyor. Level → düz veri dönüşümü ana thread'de ve çekirdeğin dışında kalmalı; toplu taramada asset'leri kirletmediğini test et.
- **Durum geri yükleme.** `SimulationBoardState.RestoreAtRest` yalnız duran tahtayı kurar; `PieceModel` yaşam döngüsünü atlamaz, gerekirse yeni model alır.
- **Parça id'si sonucu etkiler.** Eşitlikte küçük id önce işlenir. Kutu ve asansör parçaları id'yi tahtaya girerken `NextPieceId` ile alır, yani id açılış sırasına bağlıdır. `SolverState` bu yüzden id'lerin sırasını da saklar; slot numarasını id yerine kullanma.
- **Grup kilidi:** Buz, kilit veya ip altındaki tek üye bütün combined grubun sürüklenmesini ve düşmesini engeller. Map exit'te de böyledir (ADR-012): ortağı kilitliyken kilitsiz üye de çıkmaz.
- **`CorePurityTests` metin tarar.** Yasaklı kelimeler (`UnityEngine`, `Stopwatch`, `DateTime` vb.) yorumda geçse bile test düşer.
- **HUD numarası dosya adı değildir.** Sıra için `Assets/Resources/LevelSequence.asset` esas; kampanya 2026-12-24'te yeniden dizildi, güncel eşleşme `Docs/GBP_Level_Design.xlsx` dosyasında. Silinmiş asset'e bakan bir sıra olursa toplu tarama onu `Invalid level` olarak gösterir.

## 5. Hız

2026-12-24'te Unity'nin Mono çalışma zamanında, Apple M1'de, tek thread ile ölçüldü. "Açılan tahta", bir tahtadan çıkan bütün hamlelerin üretilmesidir.

| Level | Saniyede açılan tahta |
|---|---|
| Level33 | 4.243 |
| Level6 | 2.407 |
| Level13 | 997 |
| Level98 | 391 |
| Level14 | 181 |
| Level93 | 79 |

Yoğun level'larda bir tahta 20–50 hamle ürettiği için arama derine inemez. Plandaki "level başına 5–10 saniye" hedefi bu level'larda tutmaz.

## 6. Karar: buz ve kutu zincir sırasında açılır

Kullanıcı kararı (2026-12-23): buz ve kutu plandaki gibi kalır, kilit ve ip gibi zincir sonuna ertelenmez.

- **Buz:** Sayaç her map exit'te hemen artar. Eşiği dolan parça aynı `ResolveToRest` içinde düşebilir ve çıkabilir.
- **Kutu:** Sayaç map exit'te hemen düşer; açılan satırların içeriği aynı zincirde tahtaya girer. Plan kutu içeriğinin anını açıkça yazmıyor, bu karar onu netleştirir.
- **Kilit ve ip:** 3A değişmedi. Zincir durunca açılır, ardından ikinci zincir çalışır.
- **Asansör:** Koddaki gibi `ResolveToRest` bittikten sonra değerlendirilir; açılan varsa yeniden çözülür.

Bilinen sonuç: oyunda buz ve kutu içeriği zincirden sonra etkili olduğu için, bu level'larda solver'ın tahtası oyundakinden farklı bitebilir. "Çözülebilir" ve "çözülemez" sonuçları bu yüzden kesin değildir; rapor buzlu ve kutulu level'larda bunu belirtir. Oyunun davranışı bu karar için değiştirilmeyecek.

Solver ayrıca oyuncunun her şey durana kadar beklediğini varsayar. Oyuncu animasyon sürerken de hamle yapabildiği için arama sonucu "çözülemez" kesin kanıt değildir. Tek istisna duvarların hiç bırakmadığı parçadır (1. bölüm).

## 7. Doğrulama

**Solver çözümleri gerçek oyunda.** `HeadlessGameParityPlayModeTests`, Level8, 52 (buz), 65 (kilit), 81 (ip), 33 (kutu) ve 48 (asansör) için solver'ın çözümünü gerçek `Scene1`'de oynatır; tahta her adımda aynı çıkar ve level kazanılır.

**Hamle üretici.** 98 level'da, 737 rastgele yürüyüşte 36.347 tahta için üretilen hamleler, hamleleri tek tek oynatan yavaş yöntemle karşılaştırıldı; fark çıkmadı. Bu tarama testlerde yoktur, elle yapıldı.

**Oyunla ortak kod.** `GravityResolver` hızlandırıldı; eski ve yeni hali 14.700 tahtada aynı sonucu verdi.

**Kurallar (Aşama 5).**

`HeadlessGameParityPlayModeTests` aynı hamleleri gerçek `Scene1`'de ve sahnesiz tahtada oynatır, her sürükleme adımından sonra iki tahtayı karşılaştırır: parça id'si, konum, hücre sayısı, kilit durumu, grup büyüklüğü ve çıkış sayısı. Düz, buzlu, kilitli, ipli, kutulu ve asansörlü birer level aynı çıkar. Süre sayacı ve bombalar karşılaştırmaya girmez. Karşılaştırma `Assets/Tests/Editor/HeadlessGameParityDriver.cs` içindedir; yeni bir level veya seed denemek için teste bir satır eklemek yeter.

Bunun dışında 22 level bir kez elle tarandı; 21'i aynı çıktı. Tek fark Level36'da (seed 1): iki kutu aynı anda açılırken oyunda kapak animasyonları iç içe geçtiği için içerik karışık sırada, sahnesiz tahtada ise kutu kutu girer. Konumlar aynıdır, yalnız parça id'leri kayar. Bu, 6. bölümdeki zamanlama farkıdır; id eşitlik bozduğu için sonraki bir çıkış sırasını değiştirebilir.

Taramada gerçekten tetiklenen kurallar buz, kilit, kutu ve asansördür; bazı yoğun level'larda (Level34, 86, 87) rastgele hamle hiç ilerlemedi. Frozen shredder oyunla karşılaştırılmadı, yalnız sentetik testi var; kampanyada bu özelliği kullanan level yok.

Aşama 5'te verilen sıra kararı: zincirler arasında önce açılan asansörler tamamlanır, sonra boşalan asansörler açılmaya başlar, en son kilit ve ip çözülür. Oyunda asansör ile anahtar uçuşunun sırası animasyon süresine bağlıdır.

## 8. Çalışma kuralları

- `main` dalına dokunma. `git add -A` kullanma. `.unity` ve `.prefab` dosyalarını elle düzenleme.
- **Commit'lenmemiş level dosyaları kullanıcınındır** (`Campaign/Level10, 51, 57, 59, 73, 74, 80, 82, 88, 89, 91, 92, 99` ve `CampaignUnused/Level96`). Yalnız biçim farkı değil: çoğuna parça ve joint eklenmiş. Commit etme, geri alma. Test sonuçları bu dosyalara göre değişebilir.
- Test: `env -u USERPROFILE ./Tools/run_unity_tests.sh [EditMode|PlayMode] [filtre]`. Unity Editor kapalı olmalı. Yalnız ilgili testleri çalıştır, tam paketi iş grubunun sonunda bir kez.
- Bilinen kırık testler `Tools/known_failures.txt` içinde tutulur; 2026-12-24 itibarıyla liste boş.
