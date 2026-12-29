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
Kampanya level asset'leri `Assets/Levels/Campaign/LevelN.asset` altındadır; oyundaki sıra için yalnız `LevelSequence` esastır. Sıra değişince `LevelSequence` inspector'ındaki **Rename Level Files By Play Order** butonu (`CampaignLevelRenamer`) dosyaları yeniden adlandırır; GUID'ler korunur, sırada olmayan asset'ler `Assets/Levels/CampaignUnused` altına taşınır. Kod ve testler level asset'ine yolla değil GUID ile erişmelidir. Güncel eşleşme `Docs/GBP_Level_Design.xlsx` dosyasındadır.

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

### Mevcut durumun skill'e göre değerlendirmesi (2026-12-29)
Kampanya 109 level'dır ve bölüm 6'daki ilgi eğrisine göre dizilmiştir. Level listesi, roller ve zorluklar: `Docs/GBP_Level_Design.xlsx`. Zorluklar solver hamlesi, süre ve parça sayısından çıkarılmış öneridir, oyuncu verisi değildir. `GBP_Eslesme_*` dosyaları eski sırayı gösterir.
* **Tanıtımlar:** 5. sıra dışında (aşağıya bak) hiçbir mekanik tanıtımından önce görünmez; popup level'ları ilk görünüşle aynıdır.
* **Zirveler:** Planlanan 14 Hard, 9 VeryHard (5. sıra hariç, aşağıya bak). Aralarında en az 2 level vardır ve son level hariç her zirveden sonra daha kolay bir level gelir (istisna: 21 → 22, ikisi yakın zorlukta). Planlanan ilk Hard 14. sıradaki Level72'dir; x2 ödül butonu dizideki ilk Hard etiketiyle açılır (`FirstHardLevelNumber`), bu yüzden bugün 5. sırada açılır. VeryHard ilk kez 46. sırada gelir.
* **Yeni haritalar:** 8 level `Assets/Levels/Generated/Layout_*` altındadır (Cig 5, Arti 53, CamAgaci 70, Huni 86, Kadeh 89, Kale 92, KardanAdam 94, Robot 101). Yanlarındaki `_Solution.json` çözümü `HeadlessGameParityPlayModeTests` ile oyunda oynatılır. Aynı klasördeki diğer `Layout_*` level'ları kampanyada değildir.
* **Dosya adı sıra değildir:** `LevelN` adları eski sıradan kalmadır. `CampaignRebalanceTests`, `CampaignLevelDataTests` ve `HeadlessGameParityPlayModeTests` level'lara yolla eriştiği için `CampaignLevelRenamer` çalıştırılmadan önce bu testler GUID'e geçirilmelidir.
* **Açılış:** İlk 3 level öğrenme level'ıdır (2, 3 ve 4 hamle, engel yok) ve bilerek kolaydır.
* **Kanca (5, `Layout_Cig`) bozuk:** 2026-12-28 düzenlemesi level'a Hard etiketi, buz, bomba ve kilit ekledi. Bu mekanikler 16, 23 ve 66'da tanıtılır; level bu haliyle kanca rolüne uymaz ve kayıtlı `_Solution.json` geçersizdir. Kanca engelsiz ve kolay olmalıdır (ilk hali: 18 blok, 4 hamle, son hamlede 13 blok; git `a3491a91`). 6 ve 7 bilerek sakindir.
* **Isınma (11–14):** Çözüm 7, 6, 9 ve 14 hamledir. İlk oyuncu gözleminde 13 ve 14'teki Level13 (19 hamle) ve Level14 (20 hamle) oyuncuya bıraktırdı; tahtaları değişmeden 77 ve 35. sıraya taşındılar.
* **Sıradaki sıçrama:** 19'dan 20'ye çözüm 9 hamleden 21'e çıkar (Level18); oyuncu gözlemi yok.
* **Eksik pekiştirme:** Box (33) ve Elevator (48) tanıtımlarından sonra yalnız o mekaniği tekrar eden kolay level yok.
* **Mekaniksiz zirve:** 14. sıradaki Level72 hiçbir özel mekanik kullanmıyor; zorluğu 7 büyük parçanın sırasından gelir.
* **Kısa süreler:** Solver hamlesi başına 4 saniyeden az: 42 (Level42), 46 (Level32), 52 (Level90), 95 (Level36), 98 (Level95), 106 (Level96), 108 (Level93).
* **Çözümü doğrulanmayanlar:** Excel'in Not sütununda işaretli 8 level elle oynanmalı veya solver'dan geçmeli.
* **Telemetri yok:** Temiz oynama süresi, ilk deneme kazanma ve kayıp anındaki ilerleme ölçülmüyor; skill'deki hedefler kalibre edilemez.

### Rope Block tanıtımı (Level 81)
* **Mekanik:** Rope bloğu, bağlı olduğu tüm Scissor blokları yok edilene kadar hareket etmez (sürüklenemez, düşmez, shredder'a girmez, Rocket hedefi olamaz). Her Scissor yalnız kendi rengindeki ipi keser; Hammer tüm ipleri birden keser (buz varsa önce buzu kırar).
* **Tanıt (L81):** Tek Rope, 1–2 Scissor; Scissor'lar doğrudan shredder'a ulaşabilir, Rope'un altı açık ki son ip kesilince hemen düşsün. Süre cömert, başka yeni kısıt yok (Key/Lock ile birleştirme yok).
* **Pratik / Varyasyon:** 3–4 Scissor'lu Rope; bir Scissor'ı başka bir parçanın altına koyarak sıralama gerektir; Scissor'ı Box içine koy (Rope önceden kesilmiş iple doğar).
* **Kombinasyon:** Ice + Rope / Ice + Scissor, aynı levelda Key/Lock ile birlikte. Rope'u başka parçaların taşıyıcısı (sabit destek) olarak kullan.
* **Sınır:** Rope başına en fazla 10 ip; ilk tanıtımda 3'ü geçme (renkler ayırt edilebilir kalsın).

## 6. İlgi Eğrisi: Level Dizme Kuralı

Kaynak: Jesse Schell, *The Art of Game Design*, bölüm 16 (kendi cümlelerimizle özet) ve Hale geri bildirimi. Yeni level eklerken veya sıra değiştirirken bu bölüm uygulanır.

### Eğrinin şekli
1. **Açılış:** İlk 3 level öğretir ve kolay kalır; engel, süre baskısı veya zor combo konmaz.
2. **Kanca:** 4–7 arasında bir level oyunun en keyifli anını gösterir: tek hamlede büyük parçalanma. Kolaydır; ilgi zorluktan değil gösteriden gelir. Kancadan sonraki 1–2 level sakindir, düşüş yeni yükselişi hazırlar.
3. **Yükselen zirveler:** Her zirve öncekinden biraz yüksektir. Aradaki iniş kısa olur ve yeni bir yükselişi hazırlar.
4. **Final:** En yüksek zirve en sondadır; arkasına uzun kuyruk eklenmez.

Kaçınılacaklar: en zor level'ı erkene koymak (sonrası sönük kalır), uzun düz bölge (zor olmasından daha çok sıkar), zirvesiz bitiş.

### Üç ölçek (fraktal)
| Ölçek | Bizdeki karşılığı |
| :--- | :--- |
| Bütün oyun | Bölüm zirveleri bölümden bölüme yükselir |
| Bölüm | Mekanik tanıtımı → pekiştirme → karışım → Hard → Super Hard → nefes |
| Tek level | Rahat ilk hamle → bağımlılıklar açılır → son %25'te gerilim → hızlı kapanış |

### İlgi nereden gelir
* **Olayın kendisi:** risk, yenilik, büyük değişim. Bomba, kutu/asansör açılışı, kilit ve ip zinciri, son saniyeler.
* **Sunum:** güzel ve farklı harita silüeti, parçalanma, kazanma paneli.
* **Oyuncunun kararı:** plan yapma alanı. Tek yolu olan veya rastgele kazanılan level düşük puan alır.

Anahtar anlar: combo parçalama, çözümün "tık" ettiği an, yeni mekanik veya booster, son saniyeler, kazanma paneli. İki anahtar an arasında 3 level'dan uzun boşluk bırakılmaz.

### Ölçülen örnek: Color Block Jam (300 level, kullanıcının deconstruction dosyası)
* Etiketler: 207 Normal, 54 Hard, 39 Very Hard. İlk Hard 14, ilk Very Hard 29.
* İlk 100 level'da 27 zirve var; iki zirve arası ortanca 3 level.
* 93 zirvenin 65'inden, 39 Very Hard'ın 29'undan sonra Normal level gelir.
* Yeni engel tanıtımlarının çoğu Normal level'dadır (7, 15, 25, 35, 44, 52, 61, 70, 120, 220, 270).
* 16. level'dan sonra oynama süresinin sayaca oranı (ortanca): Normal 0,75, Hard 0,92, Very Hard 0,87. Hard level süresi bitmeye saniyeler kala kazanılır.

Bunlar tek oyunun ölçümleridir, hedef olarak kopyalanmaz.

### Yeni level eklerken veya sıra değiştirirken kontrol listesi
1. Tanıtım sıraları (8, 16, 23, 33, 48, 66, 81), booster sıraları (4, 6, 10) ve kanca sırası (5) sabittir. Hiçbir mekanik tanıtımından önce görünmez.
2. Tanıtımdan sonra aynı mekaniği tekrar eden en az 2 kolay veya orta level gelir, Hard sonra gelir.
3. İlk 15 level'da çözüm uzunluğu, o ana kadarki en uzun çözümün yaklaşık 1,6 katını geçmez.
4. İki zirve arasında en az 2 level bulunur; 7 level'dan uzun zirvesiz bölge kalmaz.
5. Her zirveden sonra, o zirveden belirgin biçimde kolay bir nefes level'ı gelir.
6. Bölüm sonundaki zirve, önceki bölümün zirvesinden yüksek olur. En yoğun level'lar son bölümdedir ve sonuncusu zirvedir.
7. Arka arkaya iki level aynı mekanik setini veya aynı tür haritayı kullanmaz.
8. Her level çözücüden ve kilitlenme testinden geçer. Kilitlenme oranı, rastgele, dikkatsiz, düzenli ve parçaları yukarı taşıyan simüle oynayışların kazanılamaz bir tahtada biten payıdır; bilerek sıkıştıran oynayış bu orana girmez. %2'ye kadar olan oran kabul edilir ve level bunun için değiştirilmez; %2'nin üstü düzeltilir. Düzeltme en kısa çözümü belirgin kısaltıyorsa önce onay alınır.
