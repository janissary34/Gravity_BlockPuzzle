# Mobile Puzzle Level Design — AI Skill (v1.0.0)

> **Kaynak & Standart:** Dahili seviye tasarımı, zorluk eğrisi, mekanik müfredatı ve oturum mimarisi referans dokümanı.
> Tam skill metni: `.claude/skills/mobile-puzzle-level-design/SKILL.md`. Bu dosya özet + projeye eşlemedir; sayısal hedefler HYPOTHESIS'tir, ölçülmüş değer değildir.

---

## 1. Temel İşletim Sözleşmesi (Operating Contract)
Bulmaca seviyesi tasarlarken tahtayı rastgele doldurmak yerine şu sıra izlenir:
1. **Ürün Sınıflandırması:** FAST (kısa seviyeler, hızlı akış), STAGED (tek seviye içinde birden fazla alt aşama), LONG (uzun taktiksel seviyeler) veya HYBRID.
2. **6 Mekanik Katman:** Hedef, Kaynak/Kuyruk, Erişim/Görünürlük, Kapasite, Kısıtlar ve Kurtarma (Rescue).
3. **Ölçülebilir Hedef Eğrisi:** Temiz kazanma süresi (clean run), ilk deneme kazanma oranı (first-attempt win rate), tekrar deneme yükü (retry burden).
4. **Müfredat Planı:** Her yeni mekanik için `TANIT (Introduce) → PRATİK (Practice) → VARYASYON (Vary) → KOMBİNASYON (Combine) → TEST (Mastery) → DİNLENME (Rest)`. Yeni mekanik tanıtımı asla ani zorluk sıçramasıyla (Hard/Super Hard) birleştirilmez.
5. **Sawtooth (Testere Dişi) Zorluk Eğrisi:** Düz doğrusal artış yerine; `Kolay → Orta → Zor → Rahatlama → Yeni Varyasyon → Çok Zor → Rahatlama`.

---

## 2. Altı Mekanik Katman (Mechanical Layers)
| Katman | Tasarımcı Sorusu | Örnek Parametreler |
| :--- | :--- | :--- |
| **Hedef (Goal)** | Seviyeyi ne temizler? | Hedef blok sayısı, renk hedefleri, parçalanan birimler |
| **Kaynak (Supply)** | Ne seçilebilir ve hangi sırayla gelir? | Tahtadaki parçalar, kutu/tünel içerikleri, parça şekilleri |
| **Erişim (Access)** | Hangi parçalar görünür/hareket ettirilebilir? | Öncelik sırası, kilitler, engel arkasında kalanlar, kutu kapakları |
| **Kapasite (Capacity)** | Oyuncu nerede manevra yapabilir? | Izgara boyutları ($W \times H$), darboğazlar, serbest hareket alanı |
| **Kısıtlar (Constraints)** | Seçimi ne tehlikeli kılar? | Süre sayacı (Timer), Bomba geri sayımı, Buz vuruş sayısı, Yay/Joint bağları |
| **Kurtarma (Rescue)** | Hata nasıl geri alınabilir / çözülebilir? | Freeze Timer (zamanı durdurma), Hammer (tekil blok kırma), Rocket (hat temizleme), Revive/Play On (+60s) |

---

## 3. Süre Bantları (Duration Targets)
* **FAST:**
  * L1–5: 15–35s (çekirdek eğlenceyi hızlıca yaşat)
  * L6–15: 30–65s (öğrenme ve temel ustalık)
  * L16–30: 45–90s (ilk stratejik baskı)
  * L31–50: 60–110s (ilk derinlik ve kombinasyonlar)
  * L51–100: 70–140s (olgun döngü)

---

## 4. Yeni Mekanik Tanıtımı: Görsel Baskınlık ≠ Zorluk
Yeni bir özellik tanıtılırken kural:
* Özellik **ekranda bolca yer kaplamalı ve görsel olarak baskın olmalı**, fakat **bilişsel ve kural baskısı en düşük seviyede** tutulmalıdır.
* Örneğin, Buz Blok veya Bomba ilk kez geldiğinde süre çok cömert olmalı, tahtadaki manevra alanı geniş tutulmalı, oyuncunun yeni mekaniği risksiz denemesi sağlanmalıdır.

---

## 5. Gravity BlockPuzzle İçin Eşleme

### Ürün sınıfı
* **FAST + timer.** Level = tek tahta (stage yok). Süre `GravityLevelDefinition.timeLimit`; şu an tüm level'larda 300s.
* Kurtarma: Freeze Timer, Hammer, Rocket booster'ları (level başına sayı `rocket/hammer/timerBoosterCount`).
* Zorluk etiketi: `LevelDifficulty { Normal, Hard, VeryHard }` — yalnız sunum metadatası, kuralı değiştirmez.

### Tanıtım seviyeleri (kaynak: `BoosterEconomyConfig` booster'lar için, `LevelSequence` ilk görünüm engel/mekanikler için; `Assets/Config/Boosters/*RewardConfig.asset` senkron tutulur)
Seviye numarası = `LevelSequence` sırası + 1 (`GravityLevelRuntime.CurrentLevelNumber`), dosya adı değil. `NewBoosterPanelView.GetFeatureTargetNameForLevel` aktif `LevelSequence` üzerinden her engel/mekaniğin ilk göründüğü seviyeyi ve `BoosterEconomyRuntime` üzerinden booster kilit açılışlarını dinamik çözer.
Kampanya level asset'leri `Assets/Levels/Campaign/LevelN.asset` altındadır; oyundaki sıra için yalnız `LevelSequence` esastır. Sıra değişince `LevelSequence` inspector'ındaki **Rename Level Files By Play Order** butonu veya `Gravity Puzzle/Level Authoring/Rename Campaign Levels By Play Order` menüsü (`CampaignLevelRenamer`) dosyaları yeniden adlandırır; GUID'ler korunur, sırada olmayan asset'ler `Assets/Levels/CampaignUnused` altına taşınır. Kod ve testler level asset'ine yolla değil GUID ile erişmelidir. Güncel eşleşme `Docs/GBP_Level_Design.xlsx` dosyasındadır.

| Seviye (Oyun No) | Özellik | Tür |
| :--- | :--- | :--- |
| 1–3 | Sürükleme + gravity + shredder | Çekirdek loop |
| 4 | Freeze Timer | Booster |
| 6 | Hammer | Booster |
| 8 | Combined Block (`Joints`) | Birleşik blok |
| 10 | Rocket | Booster |
| 16 | Ice Block (`frozenMoveCount > 0`) | Engel / dayanıklılık |
| 23 | Bomb Block (`PieceSpecialBlockType.Bomb`) | Aciliyet kısıtı |
| 33 | Box reveal | Erişim / reveal |
| 48 | Elevator reveal | Erişim / reveal |
| 66 | Key / Lock (`PieceSpecialBlockType.Key` / `Lock`) | Erişim kilidi |
| 81 | Rope Block (`PieceSpecialBlockType.Rope` + `Scissor`) | Erişim kilidi (çoklu bağ) |

### Mevcut durumun skill'e göre değerlendirmesi (2026-12-24)
Kampanya 101 level'dır ve bu skill'e göre dizilmiştir. Level listesi, roller ve zorluklar: `Docs/GBP_Level_Design.xlsx`. Zorluklar solver hamlesi, süre ve parça sayısından çıkarılmış öneridir, oyuncu verisi değildir. `GBP_Eslesme_*` dosyaları eski sırayı gösterir.
* **Tanıtımlar:** Hiçbir mekanik tanıtımından önce görünmez; popup level'ları ilk görünüşle aynıdır.
* **Zirveler:** 10 Hard, 8 VeryHard. Aralarında en az 2 level vardır ve son level hariç her zirveden sonra kolay bir level gelir. İlk Hard 14. sıradadır; x2 ödül butonu da ilk Hard ile açılır (`FirstHardLevelNumber`).
* **Dosya adı sıra değildir:** `LevelN` adları eski sıradan kalmadır. `CampaignRebalanceTests`, `CampaignLevelDataTests` ve `HeadlessGameParityPlayModeTests` level'lara yolla eriştiği için `CampaignLevelRenamer` çalıştırılmadan önce bu testler GUID'e geçirilmelidir.
* **Eksik pekiştirme:** Box (33) ve Elevator (48) tanıtımlarından sonra yalnız o mekaniği tekrar eden kolay level yok.
* **Tek mekanikli zirve:** 14. sıradaki Level14 yalnız Combined Block kullanıyor.
* **Kısa süreler:** Solver hamlesi başına 4 saniyeden az: 31 (Level32), 42 (Level36), 93 (Level90), 97 (Level96), 99 (Level93), 101 (Level95).
* **Çözümü doğrulanmayanlar:** Excel'in Not sütununda işaretli 15 level elle oynanmalı veya solver'dan geçmeli.
* **Telemetri yok:** Temiz oynama süresi, ilk deneme kazanma ve kayıp anındaki ilerleme ölçülmüyor; skill'deki hedefler kalibre edilemez.

### Rope Block tanıtımı (Level 81)
* **Mekanik:** Rope bloğu, bağlı olduğu tüm Scissor blokları yok edilene kadar hareket etmez (sürüklenemez, düşmez, shredder'a girmez, Rocket hedefi olamaz). Her Scissor yalnız kendi rengindeki ipi keser; Hammer tüm ipleri birden keser (buz varsa önce buzu kırar).
* **Tanıt (L81):** Tek Rope, 1–2 Scissor; Scissor'lar doğrudan shredder'a ulaşabilir, Rope'un altı açık ki son ip kesilince hemen düşsün. Süre cömert, başka yeni kısıt yok (Key/Lock ile birleştirme yok).
* **Pratik / Varyasyon:** 3–4 Scissor'lu Rope; bir Scissor'ı başka bir parçanın altına koyarak sıralama gerektir; Scissor'ı Box içine koy (Rope önceden kesilmiş iple doğar).
* **Kombinasyon:** Ice + Rope / Ice + Scissor, aynı levelda Key/Lock ile birlikte. Rope'u başka parçaların taşıyıcısı (sabit destek) olarak kullan.
* **Sınır:** Rope başına en fazla 10 ip; ilk tanıtımda 3'ü geçme (renkler ayırt edilebilir kalsın).
