# Bugfix Takip Tablosu

Dal: `bugfix-work` (main'e dokunulmaz). HUD level numarası `LevelN.asset` ile 49'dan
sonra kayar (`Assets/Resources/LevelSequence.asset`, 49. sırada `elevator_intro2`).
Testler: `env -u USERPROFILE ./Tools/run_unity_tests.sh [EditMode|PlayMode] [filtre]`;
"yeşil" = `Tools/known_failures.txt` dışında kırık yok.

Durumlar: `yapıldı` · `açık` · `onay bekliyor` · `kullanıcı doğrulaması bekliyor` ·
`kullanıcı yapacak` · `iptal`.

| ID | Madde | Durum | Commit / not |
|----|-------|-------|--------------|
| A1 | Level 25: kuyruğa giren blok engel içinden geçiyor | yapıldı · kullanıcı doğrulaması bekliyor | `e48854c5` — onaylanan (a) sunum çözümü: kuyruk gövdesinin üstündeki blok ilk dolu tahta hücresinin ötesine itilmez, çakışma kalırsa yerinde bekler. Çekirdek/solver değişmedi; ADR-010'a kural eklendi. |
| A2 | Kuyruktaki bloğun içinden blok sürüklenebiliyor | yapıldı (G3) · kullanıcı denedi, çalışıyor | Karar 2026-12-18'de değişti: ADR-011. |
| A3 | Elevator üstteki parçanın shred'ini bekliyor | yapıldı · kullanıcı doğrulaması bekliyor | `c9281d36` — `RefreshElevatorOccupancy` artık `IsOnBoard` şartı arıyor. |
| A4 | Level 8: spiral bloklar havada ayrılıyor | yapıldı · kullanıcı doğrulaması bekliyor | `15d679f7` — kök neden sunumda: `UpdateFallingVisualFloors` alt düşüşü FixedUpdate'te örnekleyip üstü bir adım geride tutuyordu. Çekirdek değişmedi (ADR-009 korunur). |
| A5 | HUD 51 (`Level50.asset`): açılışta spiral parça ayrılıyor | yapıldı · kullanıcı doğrulaması bekliyor | `a9e2b5fc` — `Piece 6` bir satır yukarı (origin y −6→−2), joint ucu aynı satıra. |
| A6 | Level 14: açılışta blok düşüyor, U-spiral sürüklenemiyor | yapıldı · kullanıcı doğrulaması bekliyor | `d45fd0d4` — (6,2) ve (7,2) gizli engelleri silindi. Kampanya taraması: başka yerleşim çakışması yok. |
| A7 | Level 20: seçili bloğun sorting çakışması | yapıldı · kullanıcı doğrulaması bekliyor | `a35010dd` — lift sırasında sprite'lar `LiftedSortingOrderOffset` (10) kadar yükselir, drop/reset'te geri yüklenir; `Docs/Presentation.md` tablosu güncellendi. |
| A8 | Engeller kesik kesik duruyor | açık · kök neden bulundu, kullanıcı doğrulaması bekliyor | Kod/atlas: kampanyada 66 engel bileşeni (44 şekil; en sık yatay 5x1 ve dikey 1x3) `BoardPresentation_Navy` atlasında karşılık bulamıyor; `GravityLevelRuntime.CreateSlicedObstacleRuns` 1x1 sprite'tan 9-slice dikdörtgenler + iç "join" yamaları çiziyor. Çözüm sanat tarafı (eksik şekiller için atlas sprite'ı). Sorting değil. |
| A9 | Bomba patlayınca tüm bloklar patlasın | iptal, mevcut davranış kalacak | Kullanıcı kararı (Q2). |
| A10 | Level 11 / 24 L blok görseli | yapıldı (kayıt) · görsel düzeltme sanatta | `3296fe93` — `Docs/KnownIssues.md` kaydı + `BrickAtlasDiagnosticsTests` (rect ölçeği ve grid yerleşimi sağlam). PNG'ye dokunulmadı. |
| B1 | Booster dağıtımı (tanı) | tanı tamam · kod hatası yok | Ödüller HUD numarasıyla (`CurrentLevelNumber`) ve PlayerPrefs ile tek seferlik veriliyor; kilit açılışları 4/6/10 (+2'şer). Periyodik bantlar yalnız HUD 14–68: 1–13 ve 69–100 arası periyodik ödül yok. Değer kararı kullanıcıda (Q3), değiştirilmedi. Not: `GravityLevelRuntime` level index'ini `CampaignProgressRuntime` ile PlayerPrefs'e yazıyor (CLAUDE.md'deki "yazılmaz" notu eski). |
| B2 | Level 6 Hammer FTUE: buton soluk, "1", basılamıyor | yeniden üretilemedi · kullanıcıdan adım bekleniyor | `HammerFirstUsePlayModeTests`: gerçek Scene1'de Level 6, üç kayıt durumu (ilk ziyaret, ders bitmiş + hammer 0, ders yarıda + restart). Üçünde de buton opak ve etkileşimli, gerçek UI ışını Hammer'a düşüyor, Freeze kapalı, dokunuş hedeflemeyi açıyor. Kod değiştirilmedi. |
| C1 | Level 18 buz sayacı | kullanıcı yapacak | `c510bac9` içinde kullanıcı değiştirdi. |
| C2 | Level 26 bomba sayacı | kullanıcı yapacak | |
| C3 | Level 27 bomba sayacı | kullanıcı yapacak | |
| C4 | Level 28 bomba sayacı | kullanıcı yapacak | |
| C5 | Level 40 çok zor | yapıldı · oyunda doğrulama bekliyor | Onaylandı: 2x2 kilit parça (`Piece 2`) buz 4→2. Zorluk etiketi (VeryHard) değişmedi. `CampaignRebalanceTests`. |
| C6 | Level 45-47 çok zor | yapıldı · oyunda doğrulama bekliyor | Onaylandı: 45 süre 180→270; 46 süre 180→240, bomba 60→90 sn; 47 kutu hedefi 5→2. `CampaignRebalanceTests`, tahta sorunu yok. |
| C7 | HUD 59 (`Level58.asset`) çok zor | yapıldı · oyunda doğrulama bekliyor | Onaylandı: çıkış ağzındaki buz (`Piece 16`) 14→6, üst küme buzu (`Double 30`) 15→8; 12 boş parça kaydı silindi. `CampaignRebalanceTests`, tahta sorunu yok. |
| D1 | Buza düşünce farklı ses | kodda var · kulakla doğrulama bekliyor | `PuzzleDragController` → `TryPlayIceBlockHit` (görünür buzlu bloğa iniş, normal `PieceLanded` yerine); klip atanmış. |
| D2 | Buza/ipe tıklayınca reddetme sesi | kullanıcının commit'lenmemiş çalışmasında · kulakla doğrulama bekliyor | `IcePieceTapped` / `RopePieceTapped` + config klipleri çalışma dizininde; dokunulmadı. |
| D3 | Bomba blok shred sesi | kullanıcının commit'lenmemiş çalışmasında · kulakla doğrulama bekliyor | `BlockShredder` → `TryPlayBombShred`, `bombShredClips` çalışma dizininde; dokunulmadı. |
| D4 | Level açılış sesi yerleşim bitene kadar | yapıldı · kulakla doğrulama bekliyor | `de9e2e7d` — 0,43 sn'lik klip bir kez çalıyordu, yerleşme büyük tahtada >1 sn. Klip yerleşme bitene kadar art arda tekrarlanıyor (tek bağlı sequence). |
| D5 | New feature paneli önce, sonra yerleşme sesi | yapıldı · kullanıcı doğrulaması bekliyor | `f8f2b552` — onaylanan seçenek 1: panel önce açılır, parçalar başlangıç pozunda bekler; panel kapanınca yerleşme animasyonu + sesi + giriş kilidi başlar. Booster dersi giriş kilidi bitince başlar. Not: `ClaimQueuedBoosterReward` hiç çalışmıyor gibi (`Dismissed` önce tetiklenip bekleme bayrağını siliyor); bu yol yalnız milestone olmayan ödüllerde kullanılıyor, dokunulmadı. |
| D6 | Roket sabitleme süresi + senkron ses | yapıldı · kulakla doğrulama bekliyor | `ed1604a4` — sabitleme beklemesi 0,45→0,55 sn (latch klibi 0,51 sn). Not: giriş klibi 0,71 sn, uçuş 0,6 sn; ~0,1 sn latch'e taşıyor, değiştirilmedi. |
| D7 | Buz sayaç / spiral kırılma ses seviyesi | kodda var · seviye kararı kullanıcıda | `SoundFeedbackConfig`: buz sayaç 0,45 (Hammer'la 1), yay kırılma 1,4 (0–2 aralığı). Hedef değer verilmedi, değiştirilmedi. |
| D8 | FreezeTimer sesleri | kodda var · kulakla doğrulama bekliyor | `TimerBooster`: giriş swish → ortada tik loop → uçuş swish → impact; ayrı `FreezeTimerAudioSource` prefab atanmış, iptal/bitişte `StopFreezeTimerSequenceAudio`. Eksik ses olayı yok. |
| E1 | Buz çözülürken görüntü bozuluyor | yapıldı · cihazda görsel doğrulama bekliyor | kök neden bulundu: çubuk (1x2/2x1/1x3/3x1) buzlu parça çözülürken solan buz katmanı uzun ekseninde iki kat boyda çiziliyordu (`CaptureWholePieceIceReleaseLayer` pozu sprite/drawMode'dan önce atıyordu). Poz artık en son atanıyor. Kullanıcı birleşik bloklarda görmüştü (HUD 22'de doğrulandı). |
| E2 | Buz çözülünce bloklar büyüyüp küçülüyor | yapıldı · cihazda görsel doğrulama bekliyor | E1 ile aynı kök neden ve düzeltme. |
| E3 | Hint görseli kötü | yapıldı · cihazda görsel doğrulama bekliyor | Kullanıcı kararı: el/hayalet yok (başlangıç parçası her levelda kesiciye gidemiyor), titreşim belirginleşsin. `TweenConfig`: ölçek 1,02→1,06, parlama 0,10→0,25. Zamanlama aynı: yalnız ilk hamleden önce, L1–5'te 6 sn, sonra 12 sn hareketsizlikte. |
| F1 | Haptic ve optimizasyon ayarları | yapıldı · kullanıcı doğrulaması bekliyor (cihaz) | Commit'ler doğrulandı: `6744f2f8`, `0934f648` (vSync 0, 6 kalite profili), `bd6e5b89`; `targetFrameRate = 60`, Android/iOS IL2CPP. |
| F2 | Mobil FPS ölçüm altyapısı | yapıldı · cihazda ölçüm kullanıcıda | `FrameRateMonitor` (kayan pencere: ortalama FPS + en yavaş kare) + `FpsOverlayView` (yalnız Editor/development build; release'te kendini kapatır). Overlay'i HUD'daki bir TMP yazısına Editor'de eklemek gerekiyor. Profil noktaları: `Gravity.DragController.Update/FixedUpdate`, `Gravity.Shredder.FixedUpdate`, `Gravity.Board.Update`. |
| F3 | Level 87 ← 63 dikeyi | kullanıcı yapacak | |
| F4 | Yeni level fikirleri | taslak yazıldı · uygulama solver sonrası | `Docs/LevelIdeasDraft.md`: veri formatı özeti + Matruşka Elevator, sadece Box, sadece Elevator, Box/Elevator pekiştirme. Matruşka için iç içe alan verisi yok; üst üste binen Elevator'larla yaklaşılabilir (doğrulanmadı). |
| F5 | Combo x2/x3 rozeti | açık · Polish promptu (Faz 6) | Rozet yok. Combo yalnız ses perdesi, kontak parlaması, debris, çark hızı ve bitiş flaşı boyutunu artırıyor (`BlockShredder`, `ShredderContactGlowView`). |
| F6 | Sol üstteki iki beyaz ok | araştırıldı · kullanıcı kararı: kalsın | `InGameUI.prefab` içindeki `Debug_Next_Level_Button` ve `Debug_Previous_Level_Button` (`DebugLevelStepButton`, `ArrowLeftIcon` sprite'ı): ödül vermeden level atlatan test butonları. Prefab'da aktif ve kodda build koruması yok: release build'de de görünür ve çalışır. |
| G1 | Level 86 (`Level85.asset`): parça shredder'a sürüklenemiyor | yapıldı · telefonda doğrulama bekliyor | Parça zaten zemin satırındaydı (ızgarada altında satır yok), shredder'a yalnız bırakınca gidiyordu. Zemindeki parça shredder'a çıkabilecekken parmak `DragExitPushFineCells` (3) kadar aşağı itince sürükleme normal bırakma olarak biter. Çekirdek kuralı ve solver değişmedi. EditMode testleri: `DragExitPushTests`. |
| G2 | Düşen parçalar arası görsel sıra (üst üste 2-3 parça yer değiştiriyor) ve combined bloğun düşüşte kısa süre ayrılması | yapıldı · oyunda doğrulama bekliyor | `UpdateFallingVisualFloors` yalnız düşen parçaları ve dış gövdeleri zemin sayıyordu; bekleyen (hold) ve release-snap parçalar zemin değildi, combined üyeler birbirini ayrı ayrı zemin alıp bir fixed adım geride kalıyordu. Zemin hesabı saf `FallVisualFloorPlanner`a taşındı: tek geçiş, hold/snap dahil, combined üyeler tek katı gövde. Çekirdek değişmedi. EditMode: `FallVisualFloorPlannerTests`. PlayMode doğrulaması yapılmadı (Editor açıktı). |
| G3 | Kuyrukta shredder'a giren bloğun içinden sürükleme / bırakma (Sorun 1, A2) | yapıldı · kullanıcı Unity'de denedi, çalışıyor (2026-12-18) | Map exit'te çıkan bloğun ayak izi çekirdekte `Reserved` kalır (`TryReserveExitedFootprint`); gövde hücreyi bırakınca `ExitedFootprintReservations` tek tek serbest bırakır ve gravity'yi uyandırır. Gövde yok olunca veya `ExitedFootprintMaxSeconds` dolunca hepsi bırakılır. `ShredderConfig.ReserveExitedFootprint` kapatırsa eski davranış. Solver/headless etkilenmez. EditMode: `ShredderQueueReservationTests`, `GravityResolverTests`. Geri dönüş: `checkpoint/before-queue-reservation`. |

## Raporlanan veri sorunları

* `LevelSequence.asset`: HUD 89 (`2875ae192fd2c4ab2814d71d56c0a574`) ve HUD 99
  (`fe03ea92ed24640f5837500aeda67f52`) silinmiş asset GUID'lerine işaret ediyor
  (yükleme `null`).
