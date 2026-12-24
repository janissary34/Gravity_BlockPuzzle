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
Kampanya level asset'leri `Assets/Levels/Campaign/LevelN.asset` altındadır; `N` oyundaki sıradır (`LevelSequence` sırası + 1). Sıra değişince `LevelSequence` inspector'ındaki **Rename Level Files By Play Order** butonu veya `Gravity Puzzle/Level Authoring/Rename Campaign Levels By Play Order` menüsü (`CampaignLevelRenamer`) dosyaları yeniden adlandırır; GUID'ler korunur, sırada olmayan asset'ler `Assets/Levels/CampaignUnused` altına taşınır. Kod ve testler level asset'ine yolla değil GUID ile erişmelidir. Plan Excel'indeki Level No tasarlanmamış slotları da sayar; eşleşme "Oyun No" sütunundadır.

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
Numaralar oyundaki sıradır (`LevelSequence` sırası + 1). Etiketler ve süreler asset'lerden okundu; oyuncu verisi değildir.
* **Tanıtım popup'ları uyumlu:** Her mekaniğin popup level'ı, oyunda ilk göründüğü level ile aynı.
* **Rope zirvesi tanıtımdan sonra:** Rope 81'de tanıtılıyor, ilk Rope zirvesi 87'de, en yoğunu 95'te (Level71). Solver Level71 için henüz çözüm bulamadı (sonuç: bilinmiyor); elle oynanmalı.
* **Tek mekanikli zirve:** 80'deki Level99 yalnız Combined Block kullanıyor; zirveler bilinen mekaniklerin kombinasyonu olmalı.
* **Tanıtımdan sonra pekiştirme zayıf:** Box 33'te tek kutuyla tanıtılıyor, 34'te 4 kutu ve 41 parça var. Key / Lock 66'da bir çiftle tanıtılıyor, 67'de 60 saniyede 8 çift var.
* **Zirveler kümeleniyor:** 36–47 arasındaki 12 level'ın 9'u Hard veya VeryHard. Skill her zirveden sonra rahatlama ister.
* **Etiketler plandan farklı:** 98 level'ın 17'sinde asset etiketi `Docs/GBP_Eslesme_100Levels.csv` planıyla uyuşmuyor (ör. 40 ve 41 planda Medium, asset'te VeryHard). CSV'deki "Oyun No" sütunu 49–70 arasında gerçek sıradan 1 geride; o aralıkta "Level No" gerçek sıradır. 70–100 arasında yerleri değişen level'lar (70, 71, 80, 85, 95, 100) CSV planına henüz işlenmedi.
* **Erken Hard etiketi:** 6. sıra Hard; aynı level Hammer'ı tanıtıyor. Skill L1–10'da Hard önermiyor.
* **Süre dağılımı düzensiz:** Normal etiketli 9 level 60 saniye (15, 22, 32, 67, 68, 69, 83, 91, 93), 21 level 300 saniye. Süre, ölçülen temiz oynamaya göre ayarlanmalı.
* **Eksik slotlar:** 89 ve 99. sıralar silinmiş asset'e bakıyor. Bu yüzden `CampaignLevelRenamer` çalışmaz ve `LevelN` dosya adları 49. sıradan sonra oyun sırasıyla aynı değildir.
* **Tanıtım sıklığı:** 4 / 6 / 8 / 10'da art arda yeni bir şey geliyor; skill L1–15 için ~3–6 level aralık öneriyor.
* **Telemetri yok:** Temiz oynama süresi, ilk deneme kazanma ve kayıp anındaki ilerleme ölçülmüyor; skill'deki hedefler kalibre edilemez. Çözülebilirlik kontrolü için `Docs/SolverHandoff.md`.

### Rope Block tanıtımı (Level 81)
* **Mekanik:** Rope bloğu, bağlı olduğu tüm Scissor blokları yok edilene kadar hareket etmez (sürüklenemez, düşmez, shredder'a girmez, Rocket hedefi olamaz). Her Scissor yalnız kendi rengindeki ipi keser; Hammer tüm ipleri birden keser (buz varsa önce buzu kırar).
* **Tanıt (L81):** Tek Rope, 1–2 Scissor; Scissor'lar doğrudan shredder'a ulaşabilir, Rope'un altı açık ki son ip kesilince hemen düşsün. Süre cömert, başka yeni kısıt yok (Key/Lock ile birleştirme yok).
* **Pratik / Varyasyon:** 3–4 Scissor'lu Rope; bir Scissor'ı başka bir parçanın altına koyarak sıralama gerektir; Scissor'ı Box içine koy (Rope önceden kesilmiş iple doğar).
* **Kombinasyon:** Ice + Rope / Ice + Scissor, aynı levelda Key/Lock ile birlikte. Rope'u başka parçaların taşıyıcısı (sabit destek) olarak kullan.
* **Sınır:** Rope başına en fazla 10 ip; ilk tanıtımda 3'ü geçme (renkler ayırt edilebilir kalsın).
