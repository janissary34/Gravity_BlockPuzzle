# Yeni Level Fikirleri — Taslak

> Durum: **taslak**. Uygulama ve zorluk ayarı solver (Docs/SolverPlan.md) çalıştıktan sonra yapılır; burada yalnız fikir ve veri karşılığı var. Ayrıntılı tasarım kuralları için Docs/LevelDesignSkill.md.

## Level veri formatı özeti (`GravityLevelDefinition`)

| Alan | Anlamı |
|---|---|
| `boardColumns` × `boardRows`, `subdivisions` (4) | Tahta boyutu; hücre başına 4×4 ince hücre. Kurallar ince ızgarada çalışır. |
| `timeLimit`, `difficulty`, `coinAmount` | Süre (sn), etiket (Normal / Hard / VeryHard), ödül. |
| `rocketBoosterCount`, `hammerBoosterCount`, `timerBoosterCount` | Level verisindeki booster sayıları; oyuncunun booster'ları envanter ve kilit açma kurallarından gelir (bkz. BUGFIX_STATUS B1). |
| `exitWidth`, `shredderCount`, `shredders`, `frozenShredderSections` | Kesici çıkışı ve buzlu kesici bölümleri (ADR-007). |
| `obstacles`, `inactiveBoardCells`, `inactiveFineCells`, `pins` | Sabit engeller ve kapalı hücreler. |
| `pieces` (`PieceDefinition`) | `pieceId`, `origin` (ince hücre), `quarterTurns`, `cells`, `paletteId` / `visualId`, `specialBlockType` (Normal, Ice, Bomb, Key, Lock, Scissor, Rope), `frozenMoveCount` (buz: kaç parça yok olunca çözülür), `bombTimerSeconds`, `lockKeyPieceId`, `ropeScissorPieceIds` (en çok 10). |
| `joints` (`JointDefinition`) | İki parçayı yayla birleştirir (combined block): `endpointA` / `endpointB` = `pieceId` + `localBlockOrigin`. |
| `boxes` (`BoxRevealDefinition`) | `bounds` + `hiddenPieces` + `targetShredCount`: o kadar parça kesiciye girince (ya da Hammer ile kırılınca) açılır. |
| `elevators` (`ElevatorRevealDefinition`) | `bounds` + `hiddenPieces`: alanın üstündeki normal parçaların hepsi alandan çıkınca kapılar açılır. Sayaç yok. |

`hiddenPieces` yalnız parça tutar; bir Box ya da Elevator başka bir alanın içine veri olarak yerleştirilemez. Alanlar ayrı listelerde durur, Editor üst üste binen Box ve Elevator'ı çizebiliyor.

## Fikirler

### 1. Matruşka Elevator
- **Fikir:** İç içe katmanlar. Elevator açılınca içinden yeni parçalar çıkar, onlar bir sonraki katmanı kapatır.
- **Veri karşılığı:** İç içe Elevator verisi yok. Yakın kurgu: aynı bölgeye üst üste binen, sınırları küçülen birkaç Elevator. Dıştaki açılınca içinden çıkan parçalar, iç Elevator'ın üstündeki parçalar olur. Çalışma zamanında birden çok üst üste binen alanın doğru sırayla açıldığı **doğrulanmadı**. Gerekirse açılma kuralına küçük bir eklenti ister (bkz. AGENTS.md: önce denetim).
- **Rol:** Elevator tanıtımından sonra "varyasyon" leveli.

### 2. Sadece Box
- **Fikir:** Tahtada yalnız Box mekaniği. 2–3 Box, farklı `targetShredCount` (ör. 2, 4, 6); açılma sırası oyuncunun hangi parçayı önce kestiğine bağlı.
- **Veri karşılığı:** Mevcut alanlarla kurulabilir (`boxes`, `hiddenPieces`, `targetShredCount`).
- **Rol:** Box tanıtımının hemen arkasından "tekrar" leveli; buz, bomba, kilit yok.

### 3. Sadece Elevator
- **Fikir:** Yalnız Elevator. Oyuncu üstteki parçaları çıkış sırasına göre boşaltır; kapı açılınca iç parçalar kesiciye yol bulur.
- **Veri karşılığı:** Mevcut alanlarla kurulabilir (`elevators`, `hiddenPieces`).
- **Rol:** Elevator tanıtımının "tekrar" leveli.

### 4. Box / Elevator pekiştirme
- **Fikir:** İkisi aynı tahtada: Box sayacı, Elevator'ın üstündeki parçaları kestirerek ilerler; Elevator içeriği de Box'ın açılması için gereken parçaları verir.
- **Veri karşılığı:** Mevcut alanlarla kurulabilir. Kilitlenme (Box sayacına yetecek parça kalmaması) solver ile kontrol edilmeli.
- **Rol:** "Birleştirme" leveli; tanıtımlardan en az 4–7 level sonra.

## Açık sorular
- Matruşka için gerçek iç içe Elevator verisi mi isteniyor, yoksa üst üste binen alanlar yeterli mi?
- Bu levellerin sekanstaki yerleri (Docs/LevelDesignSkill.md'deki tanıtım sırası) kullanıcı onayıyla belirlenecek.
