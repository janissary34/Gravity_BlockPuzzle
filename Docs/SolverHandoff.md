# Solver Devir Notu

Tarih: 2026-12-23 · Dal: `bugfix-work` · Bakılan son kod commit'i: `1b3215d2`

Bu not, solver işini devralan ajan içindir. Tasarımın tamamı `Docs/SolverPlan.md` dosyasında; burada güncel durum, planın kodla uyuşmayan yerleri ve ilk adım var. Plan ile bu not çelişirse kodu kontrol et; buz ve kutu zamanlamasında ise 6. bölümdeki karar geçerlidir. 3. bölümdeki farklar koddan doğrulandı.

## 1. Durum

Amaç: Bir level'ın booster kullanmadan çözülüp çözülemediğini, en kısa çözümünü ve zorluk ölçülerini sahne açmadan bulmak; ardından bütün kampanyayı Editor'den toplu taramak.

| Aşama | İçerik | Durum |
|---|---|---|
| 0–4 | Gravity, map exit, sonuç, sürükleme ve bırakma kuralları saf C#'ta (`Assets/Scripts/Core/Simulation`) | bitti (son: `c14a3445`, 2026-12-14) |
| 5 | Sahnesiz level yükleme + saf C# buz/kilit/ip/kutu/asansör kuralları | **başlanmadı, sıradaki iş** |
| 6 | `SolverState`, kopyalama, hash | başlanmadı |
| 7 | Hamle üretici | başlanmadı |
| 8 | Arama (BFS, bütçe aşılırsa A*) | başlanmadı |
| 9 | Editor penceresi, toplu tarama | başlanmadı |

Planın 6 tasarım kararı kullanıcı tarafından onaylandı (`beedb06e`, 2026-12-15). Sonrasında bugfix, ses, haptic ve performans işine geçildi. `HeadlessLevelData`, `SolverState`, `LevelSolver` gibi plan tiplerinin hiçbiri hiçbir dalda yok.

Tek öncü kod: `Assets/Tests/Editor/CampaignLevelDataTests.cs` içindeki `CampaignBoard` ve `SolverAssumptionRules`. Gerçek bir level asset'ini sahnesiz yükleyip `ResolveToRest` çalıştırıyor. Yalnız başlangıçtaki buzu biliyor; sayaç, kilit, ip, kutu, asansör ve joint'li grup kilidi yok. Aşama 5 için başlangıç noktası olarak kullan.

## 2. Okuma sırası

1. `CLAUDE.md`, `AGENTS.md` (`AGENTS.md` içindeki `agy`/Gemini incelemesi yalnız Codex içindir)
2. `Docs/SolverPlan.md`
3. `Docs/Decisions/ADR-010`, `ADR-009`, `ADR-011`, `ADR-003`, `ADR-006`
4. `Assets/Scripts/Core/Simulation/`, özellikle `IBoardRuleQueries.cs` ve `BoardSimulationResolver.cs`
5. Taşınacak kurallar: `PrototypeBoard` (`Assets/Scripts/PrototypeBootstrap.cs`, `IBoardRuleQueries` üyeleri), `RevealAreaCoordinator`, `KeyLockCoordinator`, `RopeScissorCoordinator`, `FrozenShredderCoordinator`

`Docs/HANDOFF.md` 2026-12-15 tarihli ve bugfix bölümü eski. Oradaki `IsCellOccupiedByShredderQueue` planını **uygulama**; sorun ADR-010 ve ADR-011 ile başka yoldan çözüldü. Güncel bugfix kaydı: `Docs/BUGFIX_STATUS.md`.

## 3. Plan ile kod arasındaki farklar

Buz ve kutu satırlarında solver **planı** izler (karar: 6. bölüm). Diğer satırlarda "Kodda olan" sütunu esas alınır.

| Konu | Planda yazan | Kodda olan |
|---|---|---|
| Buz sayacı | Her map exit'te 1 artar | Oyunda parça **kesiciye girince** artar (`NotifyPieceDestroyed` → `AdvanceIceCountersForDestruction`), yani çıkış zinciri çözüldükten sonra. `OnPieceCommittedMapExit` içindeki anında artış yalnız `PuzzlePiece` olmayan testler içindir. `BoardSimulationResolver` sınıf yorumu da bu konuda eski. |
| Kutu içeriği | Ne zaman tahtaya girdiği belirtilmemiş | Kutu sayacı map exit'te hemen düşer. İçerik ise kapak animasyonu ilerledikçe (`HandleBoxExposure`), kalanlar açılış bitince (`CompleteBoxUnlock`) eklenir. Zincirin içinde değil, sonrasında. |
| Asansöre giriş | Açılana kadar alana girilemez | `Locked` asansör girişi **engellemez**. Yalnız `Unlocking` sırasında dışarıdan giriş yasak (`RevealAreaCoordinator.CanMovePiece`). |
| Asansörün açılması | Alanda aktif parça kalmayınca | Yalnız `IsOnBoard` olan ve tahtadan ayrılmayan parçalar sayılır (`c9281d36`, `cb4c8df2`). Açılmamış kutunun alanla kesişen, henüz çıkmamış içeriği de asansörü kapalı tutar. Kontrol `ResolveToRest` bittikten sonra çalışır; içerik `Unlocking` başında eklenir. |
| Combined block | ADR-008'e dayanıyor | ADR-009 geçerli: kesiciye değen üye tek başına çıkar, bağı kopar, ortak tahtada kalır. |
| Çıkan parçanın ayak izi | Yok | ADR-011: oyunda gövde ayrılana kadar hücreler `Reserved`. Solver bunu bilerek yok sayar ve hücreyi hemen boş kabul eder. `IsLandingSupportedByShredder` solver'da `false` dönebilir. |
| Yol doğrulama | `CanTraverseGroupTo` ile de olabilir | Bu metot hedefe yalnız doğrudan ilerlemeyi dener. Köşeli yollarda ulaşılabilir hedefi reddeder; BFS'in bulduğu yolu adım adım uygula. |
| Level boyutu | 3–8 sütun, 6–25 parça | Yüklenebilen 98 level: 4–12 sütun, 4–15 satır, kutu/asansör içeriğiyle medyan 16, en fazla 65 parça. 22 level 25 parçayı aşıyor. En fazla 26 joint, yani 64 bitlik maske yeterli. |

## 4. Kodlarken takılacağın yerler

- **`LevelBoardSnapshotBuilder` saf değil.** `UnityEngine` kullanıyor, `Debug.LogWarning` yazıyor ve `LockUnlockedBoxes()` ile level asset'ini bellekte değiştirebiliyor. Level → düz veri dönüşümü ana thread'de ve çekirdeğin dışında kalmalı; toplu taramada asset'leri kirletmediğini test et.
- **Durum geri yüklenemiyor.** Resolver'lar `SolverState` değil `LevelBoardSnapshot` + `PieceModel` alıyor. `PieceModel`, `OpenFreefall` durumundan `Placed` durumuna dönemez ve her örnek kendi geçiş tablosunu kurar. Aşama 6 için ya her düğümde yeni model kurulmalı ya da çekirdeğe açık bir "durumu geri yükle" API'si eklenmeli. İkincisi daha hızlı olur ama yaşam döngüsü kuralını atlamamalı.
- **Parça id'si sonucu etkiler.** Eşitlikte küçük id önce işlenir. Kutu ve asansör parçaları id'yi tahtaya girerken `NextPieceId` ile alır, yani id açılış sırasına bağlıdır. Sabit slot numarasını id yerine kullanırsan oyunla sıra farkı doğar.
- **Grup kilidi:** Buz, kilit veya ip altındaki tek üye bütün combined grubun sürüklenmesini ve düşmesini engeller. Map exit ise üye bazında kontrol edilir (`CanAdmitToMapExit`): ortağı kilitli olsa bile kendisi kilitsiz olan üye kesiciye tek başına çıkabilir.
- **`CorePurityTests` metin tarar.** Yasaklı kelimeler (`UnityEngine`, `Stopwatch`, `DateTime` vb.) yorumda geçse bile test düşer.
- **HUD numarası dosya adı değildir.** Sıra için `Assets/Resources/LevelSequence.asset` esas; HUD 49 `elevator_intro2`, sonrası kayık. HUD 89 ve 99 silinmiş asset'e bakıyor; toplu tarama bunları `InvalidLevel` olarak raporlamalı, çökmemeli.

## 5. Hız: plan bütçesi büyük level'larda tutmuyor

2026-12-23'te saf çekirdek Unity dışında ölçüldü (Apple M1, .NET Release, tahta zaten dururken tek `ResolveToRest`, çalışma dizinindeki level'lar, özel blok kuralları devre dışı):

| Level | Parça | Joint | Süre |
|---|---|---|---|
| Level6 | 6 | 0 | 0,03 ms |
| Level13 | 14 | 3 | 0,10 ms |
| Level93 | 35 | 26 | 0,26 ms |

150.000 durum için yalnız bu çağrı Level93'te yaklaşık 39 saniye eder. Gerçek süre daha uzun olur, çünkü tekrar eden durumlar, erişim taraması ve kopyalama da maliyet ekler. Plandaki "level başına 5–10 saniye" hedefi bu yüzden yoğun level'larda gerçekçi değil. Unity Editor'ün Mono çalışma zamanındaki süre ölçülmedi. Aşama 8'den önce Editor'de ölç, bütçeyi ona göre belirle.

## 6. Karar: buz ve kutu zincir sırasında açılır

Kullanıcı kararı (2026-12-23): buz ve kutu plandaki gibi kalır, kilit ve ip gibi zincir sonuna ertelenmez.

- **Buz:** Sayaç her map exit'te hemen artar. Eşiği dolan parça aynı `ResolveToRest` içinde düşebilir ve çıkabilir.
- **Kutu:** Sayaç map exit'te hemen düşer; açılan satırların içeriği aynı zincirde tahtaya girer. Plan kutu içeriğinin anını açıkça yazmıyor, bu karar onu netleştirir.
- **Kilit ve ip:** 3A değişmedi. Zincir durunca açılır, ardından ikinci zincir çalışır.
- **Asansör:** Koddaki gibi `ResolveToRest` bittikten sonra değerlendirilir; açılan varsa yeniden çözülür.

Bilinen sonuç: oyunda buz ve kutu içeriği zincirden sonra etkili olduğu için, bu level'larda solver'ın tahtası oyundakinden farklı bitebilir. "Çözülebilir" ve "çözülemez" sonuçları bu yüzden kesin değildir; rapor buzlu ve kutulu level'larda bunu belirtmeli. Oyunun davranışı bu karar için değiştirilmeyecek.

Solver ayrıca oyuncunun her şey durana kadar beklediğini varsayar. Oyuncu animasyon sürerken de hamle yapabildiği için "çözülemez" sonucu hiçbir level'da kesin kanıt değildir.

## 7. İlk adım: Aşama 5

Her adım ayrı commit, önce kırmızı test:

1. `HeadlessLevelData` ve onu `GravityLevelDefinition`'dan üreten dönüştürücü. Test: yüklenebilen 98 level'da engel, parça ve joint yerleşimi `LevelBoardSnapshotBuilder` sonucuyla aynı.
2. `HeadlessBoardRuleQueries`, önce özel mekaniği olmayan level'lar (HUD 1–15, 37, 41, 43, 45, 52, 72, 93, 100). HUD 8, 9 ve 11–15 joint içerir.
3. Buz (52 level), sonra bomba, kilit/anahtar, ip/makas.
4. Asansör (16 level), en son kutu (12 level). En riskli parça kutu.
5. Frozen shredder kampanyada hiç kullanılmıyor; en sona bırak.

Bitti ölçütü `SolverPlan.md` Aşama 5'te. Ek olarak en az bir buzlu, bir kilitli, bir kutulu ve bir asansörlü level'da aynı hamle dizisi hem oyunda hem sahnesiz çalıştırılıp son tahta karşılaştırılmalı; yalnız başlangıç durumunu karşılaştırmak kural farklarını yakalamaz. Buz ve kutu testlerinde 6. bölümdeki zamanlama farkından doğan sapma beklenir; testi bunu ayırt edecek şekilde kur, başka sapmaları hata say.

## 8. Çalışma kuralları

- `main` dalına dokunma. `git add -A` kullanma. `.unity` ve `.prefab` dosyalarını elle düzenleme.
- **Commit'lenmemiş 13 level dosyası kullanıcınındır** (`Campaign/Level51, 57, 59, 73, 74, 82, 88, 89, 91, 92, 97, 99` ve `CampaignUnused/Level96`). Yalnız biçim farkı değil: hepsine parça ve joint eklenmiş. Commit etme, geri alma. Test sonuçları bu dosyalara göre değişebilir.
- Test: `env -u USERPROFILE ./Tools/run_unity_tests.sh [EditMode|PlayMode] [filtre]`. Unity Editor kapalı olmalı. Yalnız ilgili testleri çalıştır, tam paketi iş grubunun sonunda bir kez.
- Bilinen kırık testler `Tools/known_failures.txt` içinde. 2026-12-18'de iki PlayMode testi daha kırıktı ve listede yok: `PreMove_EmptySpaceAndImmovablePieceTaps_DoNotResetIdleTimer`, `BlockDroppedIntoShredderQueueUnderObstacle_NeverRisesIntoObstacle`.
- Bu not yazılırken Unity testleri çalıştırılmadı (Editor açıktı). `1b3215d2` için test sonucu bilinmiyor; işe başlamadan EditMode'u bir kez çalıştır.
