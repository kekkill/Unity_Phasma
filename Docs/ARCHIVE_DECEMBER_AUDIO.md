# Декабрьские звуки «Архивного дома»

Учтены отдельные записи и три звуковых архива из коммита `8cef134` ветки `assets/intake`, а также `Owlish.Media.Sound.Effects.zip` из релиза `0.01`. В «Архивном доме — эксперимент» подключено девять из одиннадцати отдельных записей и варианты звуков из всех четырёх наборов. [Коммит со звуками](https://github.com/kekkill/Unity_Phasma/commit/8cef134) · [Релиз](https://github.com/kekkill/Unity_Phasma/releases/tag/0.01)

## Что сейчас можно услышать

| Исходная запись | Игровой момент |
| --- | --- |
| `heartbeat.mp3_.flac` | Перед шагом у входного порога |
| `short wind sound.wav`, `explosion1.mp3` | Порыв воздуха и низкий гул при открытии обрыва |
| `evil.ogg` | Тихая подложка охоты с плавным входом и затуханием |
| `jumpscare.wav` | Удар при успешной атаке призрака |
| `Horror Cinema 1.wav`, `Horror Cinema 4 2014.wav` | Разовые звуки у лестницы в подвал и в фотолаборатории |
| `ghostbreath.flac` | Близкое дыхание рядом с тёмным силуэтом. Автор Iwan Gabovitch по метаданным записи. |
| `scream_horror1.mp3` | Крик в точке внезапного появления перед короткой погоней |
| `pianohit.wav`, `feedbackOSC.wav` | Низкий удар и нарастающий гул в начале охоты |
| `boat.wav`, `orchestra.wav` | Короткий затихающий гул после охоты |
| `feedback.wav`, `scrape3.wav` | Акцент на первом рывке силуэта |
| `zoomc.wav`, `freakedbreath.wav` | Шорох воздуха при исчезновении после погони |
| `Human/breath-male.wav` из Owlish | Одышка игрока при полном расходе выносливости. Три коротких отрывка собраны в последовательность длиной 2,4 секунды. |

Из наборов подключены шаги по дереву, твёрдому полу и снаружи, шаги призрака, открытие и закрытие дверей, выключатели, шорох снаряжения, звуки карты, шорох записи в книге и инвентарь. В отдельных точках слышны часы, сверчки, капли, радиопомехи, гул у щитка, трубы и ткань у раскладушки. Все фрагменты в проекте сохранены в моно, 24 кГц.

На кнопках переключения этажа снова звучит прежний щелчок `MapPageClick.wav` из архивной библиотеки. Шаги записаны отдельными звуками длиной 0,15–0,22 секунды. Для игрока есть отдельные наборы ходьбы и бега по дереву, твёрдому полу и траве. У призрака два набора с более низким тембром. Выбор записи избегает последних трёх клипов, расстояние между шагами, высота тона и громкость слегка меняются.

При падении приборов лёгкие и сильные удары звучат по-разному. Для книги есть отдельный мягкий удар. Для ударов использованы отдельные записи из Owlish и Kenney, в том числе `alt-toasterstep2`, `clamour5`, `clamour11`, `hit`, `metalPot2` и `dropLeather`.

## Отдельные записи в запасе

| Запись | Где использовать |
| --- | --- |
| `dova_Carousel_master.mp3` | Проигрыватель. После начала мелодии запустить отдельное событие призрака, привязанное к комнате. |
| `FlippingPages.ogg` | Перелистывание настоящих страниц книги или журнала. |

## Полный список незадействованных файлов в наборах

### Owlish.Media.Sound.Effects.zip

- **Ambience** — Погода, отдельные события со звоном или вибрацией дома. `earthquake.wav`.
- **Cloth, Rustle** — Открытие ящиков с тканью, движение одежды или занавески. `212180__owlstorm__bag-zipper.wav`, `320138__owlstorm__blanket-movement-2.wav`, `320141__owlstorm__blanket-movement-3.wav`, `320142__owlstorm__blanket-movement-4.wav`, `320143__owlstorm__blanket-movement-5.wav`, `320144__owlstorm__blanket-movement-6.wav`.
- **Footsteps** — Запасные шаги для конкретных покрытий и быстрых перемещений. `heel-reverb4.wav`, `shoes_breath.wav`, `step2_reverb.wav`, `stumble.wav`.
- **Human** — Физическая реакция игрока или редкое проявление призрака. `SCREAM.wav`, `attention-whistle.wav`, `breath-female.wav`, `breath-female2.wav`, `click-finger-snap.wav`, `cough1.wav`, `cough2.wav`, `cough3.wav`, `drink-sip-and-swallow.wav`, `gasp1.wav`, `laugh1.wav`, `scared-breathing.wav`, `shh1.wav`, `sniff.wav`, `solo-clap.wav`, `wolf-whistle.wav`, `yawn1.wav`, `yawn2.wav`.
- **Impacts** — Предметы с разным весом, контакт с мебелью, отдельные стуки. `alt-toasterstep1.wav`, `alt-toasterstep3.wav`, `alt-toasterstep4.wav`, `clamour1.wav`, `clamour2.wav`, `clamour4.wav`, `clamour6.wav`, `clamour8.wav`, `clamour9.wav`, `djembe1.wav`, `djembe2.wav`, `djembe3.wav`, `flip.wav`, `fruit1.wav`, `fruit3.wav`, `gulp1.wav`, `gulp2.wav`, `scrape1.wav`, `shouldergrab.wav`, `slap2.wav`, `toasterstep2.wav`.
- **Misc Foley** — Щелчки предметов, замки и другие взаимодействия с реквизитом. `computer-pack-away.wav`, `pill-bottle.wav`.
- **Paper** — Карточки архива, разворот дневника, разрыв бумаги в отдельном событии. `crumples1.wav`, `crumples2.wav`, `pageturn1.wav`, `pageturn2.wav`, `paper-sketchbook-page-flips-1.wav`, `paper-sketchbook-page-flips-2.wav`, `tissue-pull.wav`.
- **Scifi** — Обработка аномалии в радио или на мониторе. `High pitched bleep.wav`, `alien effects.wav`, `blackhole.wav`, `blackhole1.wav`, `blackhole2.wav`, `computersaysno.wav`, `robotics1.wav`, `robotics2.wav`, `roboticsmaster.wav`, `siren.wav`.
- **Technology** — Телефон, проигрыватель, техника в рабочей и подсобных комнатах. `BLEEPINGCOMPUTER2.wav`, `Phone_vibrate.wav`, `Phonering-otherend.wav`, `mouse-clicks-scrolls.wav`, `plugpull.wav`, `plugpull2.wav`, `record_player.wav`, `record_player_loop.wav`.
- **UI** — Меню, уведомления и подтверждения. `UI_001.wav`, `UI_002.wav`, `UI_003.wav`, `UI_004.wav`, `UI_005.wav`, `UI_006.wav`, `UI_007.wav`, `UI_008.wav`, `UI_009.wav`, `UI_010.wav`, `UI_011.wav`, `UI_012.wav`, `UI_013.wav`, `UI_014.wav`, `UI_015.wav`, `UI_016.wav`, `UI_017.wav`, `UI_018.wav`, `UI_019.wav`, `UI_020.wav`, `UI_021.wav`, `UI_022.wav`, `UI_023.wav`, `UI_024.wav`, `UI_025.wav`, `UI_026.wav`, `UI_027.wav`, `UI_028.wav`, `UI_029.wav`, `UI_030.wav`, `UI_031.wav`, `UI_032.wav`, `UI_033.wav`, `UI_034.wav`, `UI_035.wav`, `UI_036.wav`, `UI_037.wav`, `UI_038.wav`, `UI_039.wav`, `UI_040.wav`.
- **Water** — Сантехника, лужи и протечки в конкретных помещениях. `kettle-boil.wav`, `spray-bottle.wav`, `tap-water-1.wav`.

### RPGsounds_Kenney.zip

Запасные звуки сумок, механизмов, дверей и шагов. Записи оружия можно оставить для металлического реквизита.

`beltHandle1.ogg`, `beltHandle2.ogg`, `bookClose.ogg`, `bookFlip1.ogg`, `bookFlip2.ogg`, `bookFlip3.ogg`, `bookOpen.ogg`, `chop.ogg`, `clothBelt.ogg`, `clothBelt2.ogg`, `drawKnife1.ogg`, `drawKnife2.ogg`, `drawKnife3.ogg`, `handleCoins.ogg`, `handleCoins2.ogg`, `handleSmallLeather.ogg`, `handleSmallLeather2.ogg`, `knifeSlice.ogg`, `knifeSlice2.ogg`, `metalPot1.ogg`, `metalPot3.ogg`.

### UI_SFX_Set.zip

Варианты для наведения, выбора и подтверждения в меню.

`click2.wav`, `click4.wav`, `mouseclick1.wav`, `mouserelease1.wav`, `rollover1.wav`, `rollover2.wav`, `rollover3.wav`, `rollover4.wav`, `rollover5.wav`, `rollover6.wav`, `switch1.wav`, `switch10.wav`, `switch11.wav`, `switch12.wav`, `switch13.wav`, `switch14.wav`, `switch15.wav`, `switch16.wav`, `switch17.wav`, `switch18.wav`, `switch19.wav`, `switch20.wav`, `switch21.wav`, `switch22.wav`, `switch23.wav`, `switch24.wav`, `switch25.wav`, `switch26.wav`, `switch27.wav`, `switch28.wav`, `switch29.wav`, `switch3.wav`, `switch30.wav`, `switch31.wav`, `switch32.wav`, `switch33.wav`, `switch34.wav`, `switch35.wav`, `switch36.wav`, `switch37.wav`, `switch38.wav`, `switch6.wav`, `switch8.wav`.

### ScarySFX.zip

Альтернативный пульс, радиокоды, скрежет, удары и помехи для будущих отдельных событий.

`explode.wav`, `heartbeat.wav`, `morse.wav`, `randomLFO.wav`.

Дополнительные звуки во вложенном `SfxErode.rar` для событий с радиопомехами, ударами и вибрацией. `closeloop.wav`.

Вложенный `SfxErode.rar` также содержит побайтовые копии `boat.wav`, `electric.wav`, `explode.wav`, `feedback.wav`, `feedbackOSC.wav`, `heartbeat.wav`, `morse.wav`, `orchestra.wav`, `pianohit.wav`, `randomLFO.wav`, `warpedradio.wav`, `zoomc.wav`.

## Проверка в игре

В экспериментальной миссии пройдите с улицы в дом, затем через читальный зал и санузел в подвал. Откройте и закройте дверь, переключите этаж карты, пройдите и пробегите по разным покрытиям. Уроните прибор, затем бросьте его и уроните книгу. Вызовите охоту и проверьте, что её начало и конец различимы. Отдельно запустите проявления и эпизод у парадной двери. Проверьте, что голос и шаги призрака различимы на фоне подложки, а удар и ветер совпадают с исчезновением двора.
