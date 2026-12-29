# UI Akışı Planı: Kazanma → Ödül → Yükleme → Ana Menü → Teklif

Durum: **adım 1–5, yapı inşası (7), can sistemi (8) ve ilk tanıtım (9) uygulandı.** Teklif popup'ı (6) en sona bırakıldı. Referans: Thread Fever ekran kaydı (20 sn), kare kare ölçüldü.
Yazılı açıklama ile video çeliştiğinde video esas alındı.

## 1. Videodan ölçülen akış

Süreler, son hamlenin bittiği andan (0,0) itibaren saniye cinsindendir.

| An | Ne oluyor |
|---|---|
| 0,1 | Ekran tek karede kararır, HUD karartmanın arkasında kalır |
| 0,1–0,4 | Yuvarlak madalyon büyür, hafif taşıp oturur |
| 0,2–0,7 | Logonun ilk kelimesi harf harf gelir |
| 0,7–1,1 | İkinci kelime küçükten fırlar, taşar, oturur |
| 1,4–3,0 | Havai fişekler; 2,5'ten sonra logo küçülerek kaybolur |
| 3,1 | Alt "Win Streak" paneli animasyonsuz gelir |
| 3,4 | Konfeti, alt başlık, kumbara ve ödül ikonları birlikte açılır; seri çubuğu dolar |
| 3,5–4,3 | "Good Job!" harf harf gelir |
| 3,6–4,1 | 5 coin kumbaraya düşer, balon 1300 → 1350 sayar |
| 4,2 | Claim ve x2 butonları açılır |
| Claim | Yaklaşık 0,8 sn yükleme ekranı, sert geçiş |
| Menü +0,0 | Buton hâlâ **eski** level'ı gösterir, seri çubuğu dolar |
| Menü +0,3 | Kumbara ve etkinlik ikonlarının yanında küçük ödüller belirir |
| Menü +0,6–0,9 | Buton beyaz parlar, patlar ve **yeni** level'a döner |
| Menü +0,8–2,5 | "+30" ve "+78" çıkar; coin'ler sayaca, puan ikonu alt sekmeye uçar |
| Menü +2,0 | Teklif popup'ı açılır |

Yazılı açıklamadan farklı olanlar:

* Kutlama 2 değil **3 saniye** sürüyor.
* Üst çubuğun hedefi Level 30 değil **Level 50**.
* Kurdele "x4" değil **"x2 Value"**.
* Popup, coin'ler bitmeden açılıyor. Bizde coin'ler bittikten sonra açılacak; sayaç karartmanın altında kalmasın.
* Yükleme ikonu kayıtta hareket etmiyor. Bizde dişliler dönecek.
* Oyunumuzun zemini `#2B327A` değil, yaklaşık `#4D4CB3`. Izgara kareleri `#1B185E` ve `#2C2974`.

## 2. Durum makinesi

Mevcut `StateMachine<TState>` kullanılır, yenisi yazılmaz. Oyunun `GameState` akışı değişmez;
UI akışı `LevelComplete` durumundan sonra başlar. Her sahnenin kendi küçük makinesi vardır.

```text
Scene1 (WinFlowState)
  Hidden ──level temizlendi──▶ Celebration ──süre / dokunma──▶ Reward ──Claim──▶ Leaving
                                                                 └──x2──▶ RewardedAd ──▶ Reward (x2) 
                    Leaving ──▶ SplashScreenController yükleme örtüsü ──▶ Home sahnesi

Home (HomeFlowState)
  Entering ──örtü açıldı──▶ Collecting ──bitti──▶ Offer ──X──▶ Idle ──Oyna──▶ Leaving ──▶ Scene1
                 └─ödül yoksa─────────────────────────────────▶ Idle
                                  Collecting ─teklif yoksa────▶ Idle
                                  Idle ──madalyon──▶ Building ──X──▶ Idle
                                  Idle ──Oyna, can yok──▶ OutOfLives ──can geldi / X──▶ Idle
```

Kurallar:

* Coin bugünkü gibi level temizlendiği an hesaba yazılır. Animasyon yalnızca gösterimdir; uygulama kapansa da ödül kaybolmaz.
* Geçişler tween bitişine değil süreye bağlıdır.
* `Celebration` ve `Collecting` dokununca atlanır.
* Home'a taşınan bilgi (coin, puan, seri önce/sonra) kalıcı bir "ödül fişi" olarak yazılır, Home onu bir kez okur. Yeni statik durum eklenmez.

## 3. Sahne ve Canvas hiyerarşisi

Home ayrı ve hafif bir sahnedir; `Scene1` tahta havuzlarını kurduğu için menüye uygun değildir.

```text
Scene1
└─ WinFlow (yeni prefab; FullscreenSuccess.prefab'a dokunulmaz)
   ├─ Dim
   ├─ CelebrationPanel Fireworks, Emblem(Medallion, Logo)
   ├─ RewardPanel      Title, Subtitle, PiggyBank(+Balloon), RewardRow(Coin, Blok), ClaimBtn, X2Btn
   ├─ WinStreakPanel   Header, Hint, Bar(5 bölme), RewardIcon
   └─ Confetti

Home.unity (yeni)
├─ HomeBootstrap       (sahnenin kurucusu, bağımlılıkları dağıtır)
├─ Canvas_Background   Zemin, desen
├─ Canvas_Main (1125×2436, UISafeArea)
│  ├─ TopBar           Avatar, Can, Coin, Ayarlar
│  ├─ LevelProgress    Çubuk, "Lv. N", sandık
│  ├─ LeftColumn / RightColumn   özellik butonları
│  ├─ Center           Madalyon + inşa edilen yapı (dokununca inşa ekranı)
│  ├─ StreakBar, PlayButton
│  └─ BottomTabs       Mağaza, Görev, Home, Kupa, Takım
├─ Canvas_Flight       uçan coin ve bloklar
└─ Canvas_Popup        SpecialOffer, Settings

LoadingScreen.prefab   mevcut kalıcı örtü; yeni görünüm ikinci bir alt panel olarak eklenir
```

## 4. Kod modülleri

| Klasör | Yeni sınıf | Görevi |
|---|---|---|
| `Config` | `UiFlowConfig` | **Aç/kapa anahtarı**, süreler, sahne adı |
| `Config` | `MetaRewardConfig` | Seri uzunluğu ve ödülü, kumbara artışı ve sınırı, sandık aralığı |
| `Gameplay/Meta` | `WinStreakRules`, `PiggyBankRules`, `LevelChestRules`, `LevelRewardReceipt` | Saf C# kurallar, testli |
| `Infrastructure/Services` | `PlayerMetaService` + kayıt arayüzü | Seri, kumbara, puan ve fişin tek sahibi |
| `Infrastructure/Services` | `IRewardedAdService`, `IStoreService` | Reklam ve satın alma sınırı; SDK gelene kadar "yok" cevabı |
| `Presentation/Views` | `WinCelebrationView`, `WinRewardView`, `WinStreakBarView`, `HomeScreenView`, `HomeRewardCollectView`, `SpecialOfferView` | Yalnızca görüntü |
| `Bootstrap` | `HomeBootstrap` | Home sahnesinin kurucusu |
| `Assets/Editor` | `WinFlowAuthoring`, `HomeFlowAuthoring` | Prefab ve sahneleri menüden kurar |

Hazır kullanılacaklar: `SplashSceneLoader`, `PanelEntrancePresentation`, `UiButtonSheenPresentation`,
`RotatingShinePresentation`, `SettingsPopupView`, `UISafeArea`, `JuicyButton`, `IPlayerBoosterInventory`.
`WinCoinRewardPresentation` uçuş mantığı Home için genelleştirilir, kopyalanmaz.

Eski koda dokunulan yerler: `PrototypeBoard.ShowWinPanel`, `PrototypeBoard.LoadNextLevelAfterWinPanel`,
`LevelTimerUI.OnRetryClicked` (seriyi sıfırlamak için), Build Settings (Home eklenir).

## 5. Görseller

| Parça | Kaynak |
|---|---|
| Panel, buton, başlık, mor bant, hap, coin, kalp, sonsuz kalp, klaket, "Good Job!", gökkuşağı blok | `Assets/Art/CommonAssets_UI_LionPack (1).png` |
| Konuşma balonu | `Assets/Sprites/CommonAssets_UI_LionPack.png` |
| Logo | `Assets/Art/SplashScreen.png` |
| Mağaza, görev, kupa, arkadaş, hediye, TV, reklam kaldırma, sandık, kilit | Layer Lab GUI Pro-CasualGame |
| Havai fişek, konfeti | Epic Toon FX |
| Dişli | Shredder dişlisi |

Projede uygunu olmayanlar ve geçici karşılıkları:

1. **Kumbara:** projede yalnızca düz çizim domuz yüzü var, stile uymuyor. Geçici: altın sandık.
2. **Home arka planı:** geçici: lacivert ızgara deseni ve ışık.
3. **Teklif görseli:** geçici: Layer Lab özel sandığı.

## 6. Projede olmayan sistemler

| Özellik | Öneri |
|---|---|
| Win Streak | Gerçek. İlk denemede kazanınca +1; ilk hamleden sonra "Retry" sıfırlar, devam etme (continue) sıfırlamaz. 5'te 1 booster |
| Kumbara | Gerçek birikir (level başına +50, sınır 3000). Kırma, satın alma gelince |
| Level sandığı | Gerçek. Her 20 levelda bir 200 coin; ayrıca 20: 1 Freeze, 40: 1 Hammer, 60: 15 dakika sınırsız can, 80: 1 Hammer, 100: 1 Rocket |
| Booster satın alma | Gerçek. Biten booster'ın butonunda artı çıkar; Freeze 500, Hammer 700, Rocket 1900 coin, birer adet |
| Blok | Gerçek. Kazanılan levelda öğütülen blok sayısı; madalyondaki yapıya basılı tutarak yerleştirilir. 14 yapı, toplam yaklaşık 3.900 blok; biten yapı coin verir |
| Can | Gerçek. 5 can, 30 dakikada 1 can dolar; ilk hamleden sonra kaybedilen deneme 1 can götürür. Seri çubuğunun 3. adımı 15 dakika sınırsız can verir. Can bitince beklenir, 900 coin ile doldurulur veya reklamla 1 can alınır (reklam SDK gelene kadar yayın sürümünde gizli) |
| x2 ve teklif satın alma | SDK yok. Editor'de denenir, yayın sürümünde gizli kalır |
| Günlük hediye, reklam ödülü, etkinlik, liderlik, takımlar, mağaza | "Yakında" kilitli buton |

## 7. Geri dönüş

1. **Anahtar:** `UiFlowConfig` kapatılınca eski kazanma paneli ve "sıradaki level" akışı aynen çalışır.
   `Show Home`, `Use New Loading Look`, `Show Build` ve `Use Lives` ayrı ayrı da kapatılabilir.
2. **Eski dosyalar durur:** `FullscreenSuccess.prefab`, `Main_Menu.unity` ve eski yükleme görünümü silinmez.
3. **Ayrı branch:** iş `feat/ui-flow` üzerinde, her adım ayrı commit; tek adım da geri alınabilir.
4. **Ayrı kayıt:** yeni bilgiler `GravityPuzzle.Meta.*`, `GravityPuzzle.Build.*` ve `GravityPuzzle.Lives.*` anahtarlarında tutulur; level, coin ve booster kaydı etkilenmez.

## 8. Uygulama sırası

1. Temel: config, seri/kumbara kuralları, kayıt, testler. Ekranda değişiklik yok.
2. Ödül ekranı: Good Job, kumbara, ödüller, Win Streak. **Stil onayı burada.**
3. Kutlama ekranı: madalyon, logo, havai fişek.
4. Yükleme görünümü ve Home sahnesi (animasyonsuz).
5. Home ödül toplama animasyonu.
6. Teklif popup'ı. **En sona bırakıldı.**
7. Yapı inşası: bloklar, inşa ekranı, yapılar.
8. Can sistemi: canlar, geri sayım, "canın bitti" penceresi, seriden sınırsız can.
9. İlk tanıtım: ilk kazanılan bölümden sonra Home'da inşayı ve canları bir kez anlatır (`Show Home Tutorial` ile kapanır). Müzik bölüm ile Home arasında geçerken baştan başlar.

Her adım derlenir halde biter; ilgili testler ve sahnenin ekran görüntüsüyle kapanır.
Uygulama `Architecture.md` ve `Presentation.md` dosyalarını aynı değişiklikte günceller.
