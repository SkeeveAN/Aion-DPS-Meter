// Static game knowledge shared by the browser app (i18n.js, app.js) and the server (SEO shells,
// slug backfill) - one file so an instance's English name or boss portrait is never defined twice.
// Plain ESM data, no runtime dependencies. Keys are the literal (English) names as stored in the DB.

export const GAME_NAME_TRANSLATIONS = {
  // Aion 2 instances and bosses in the site's languages (de, fr, es, ru): read from the game client's own
  // text tables (EU client), see Backend/src/data/aion2/*.json _meta.localizedNames.
  "Krao Cave": { en: "Krao Cave", de: "Kraohöhle", fr: "Grotte de Krao", es: "Cueva de Krao", ru: "Пещера крао", pt: "Caverna de Krao", ja: "クラオ洞窟", ko: "크라오 동굴" },
  "Dying Dramata's Nest": { en: "Dying Dramata's Nest", de: "Nest des Toten Dramatha", fr: "Nid du Dramata Mort", es: "Nido del Dramata Muerto", ru: "Гнездо мертвой драматы", pt: "Ninho de Dramata Morto", ja: "死んだドラマタの巣", ko: "죽은 드라마타의 둥지" },
  "Fire Temple": { en: "Fire Temple", de: "Feuertempel", fr: "Temple Divin du Feu", es: "Templo de Fuego", ru: "Храм огня", pt: "Templo Divino do Fogo", ja: "炎の神殿", ko: "불의 신전" },
  "Draupnir": { en: "Draupnir", de: "Draupnir", fr: "Draupnir", es: "Draupnir", ru: "Драупнир", pt: "Draupnir", ja: "ドラウプニル", ko: "드라웁니르" },
  "Vakron Sky Island": { en: "Vakron Sky Island", de: "Vakrons Luftinsel", fr: "Île Céleste de Vakron", es: "Isla Aérea de Vakron", ru: "Парящий остров Вакрона", pt: "Ilha Aérea de Vakron", ja: "バクロンの空中島", ko: "바크론의 공중섬" },
  "Cradle of Nihility": { en: "Cradle of Nihility", de: "Wiege des Nichts", fr: "Berceau du Néant", es: "Cuna de la Nada", ru: "Колыбель небытия", pt: "Berço do Vazio", ja: "無の揺りかご", ko: "무의 요람" },
  "Submerged Life Temple": { en: "Submerged Life Temple", de: "Versunkener Lebenstempel", fr: "Temple Divin de la Vie Englouti", es: "Templo Divino de Vida Hundido", ru: "Затонувший храм жизни", pt: "Templo Divino da Vida Submerso", ja: "沈んだ生命の神殿", ko: "가라앉은 생명의 신전" },
  "Shattered Arkanis": { en: "Shattered Arkanis", de: "Zersplitterter Arkanis", fr: "Arcanis Fragmenté", es: "Arkanis Fragmentado", ru: "Расколотый Арканис", pt: "Arcanis Despedaçada", ja: "砕けたアルカニス", ko: "조각난 아르카니스" },
  "Deus Research Base": { en: "Deus Research Base", de: "Forschungsbasis Deus", fr: "Base de Recherche Deus", es: "Base de Investigación Deus", ru: "Исследовательская база Деус", pt: "Base de Pesquisa Deus", ja: "デウス研究基地", ko: "데우스 연구기지" },
  "Abyssal Forge: Ludra": { en: "Abyssal Forge: Ludra", de: "Abgrundsveredelung: Ludra", fr: "Creuset de l'Abîme : Ludra", es: "Forja Abismal: Ludra", ru: "Закалка пропасти: Рудра", pt: "Reforja Abissal: Ludra", ja: "深淵の再錬：ルドラ", ko: "심연의 재련 : 루드라" },
  "Abyssal Forge: Ludra (Hard)": { en: "Abyssal Forge: Ludra (Hard)", de: "Abgrundsveredelung: Ludra (Schwer)", fr: "Creuset de l'Abîme : Ludra (Difficile)", es: "Forja Abismal: Ludra (Difícil)", ru: "Закалка пропасти: Рудра (Сложный)", pt: "Reforja Abissal: Ludra (Difícil)", ja: "深淵の再錬：ルドラ (難しい)", ko: "심연의 재련 : 루드라 (어려움)" },
  "Abyssal Forge: Ludra (Easy)": { en: "Abyssal Forge: Ludra (Easy)", de: "Abgrundsveredelung: Ludra (Einfach)", fr: "Creuset de l'Abîme : Ludra (Facile)", es: "Forja Abismal: Ludra (Fácil)", ru: "Закалка пропасти: Рудра (Легкий)", pt: "Reforja Abissal: Ludra (Fácil)", ja: "深淵の再錬：ルドラ (簡単)", ko: "심연의 재련 : 루드라 (쉬움)" },
  "Hall of Illusion": { en: "Hall of Illusion", de: "Illusionskorridor", fr: "Corridor d'Illusion", es: "Corredor de la Ilusión", ru: "Галерея иллюзий", pt: "Corredor da Ilusão", ja: "幻影の回廊", ko: "환영의 회랑" },
  "Corroded Decontamination Facility": { en: "Corroded Decontamination Facility", de: "Läuterungsstätte der Korrosion", fr: "Sanctuaire de Purification de l'Érosion", es: "Purificatorio de Erosión", ru: "Чистилище скверны", pt: "Posto de Purificação da Erosão", ja: "侵食の浄化所", ko: "침식의 정화소" },
  "Urugugu Canyon": { en: "Urugugu Canyon", de: "Uruguguschlucht", fr: "Canyon Urugugu", es: "Cañón de Urugugu", ru: "Ущелье ауругу", pt: "Desfiladeiro de Urugugu", ja: "ウルググ峡谷", ko: "우루구구 협곡" },
  "Ferocious Horn Den": { en: "Ferocious Horn Den", de: "Grimmhornhöhle", fr: "Grotte de la Corne Féroce", es: "Caverna del Cuerno Feroz", ru: "Логово Свирепого Рога", pt: "Gruta do Chifre Feroz", ja: "獰猛な角岩窟", ko: "사나운 뿔 암굴" },
  "Azure Breath Island": { en: "Azure Breath Island", de: "Insel des Blauatems", fr: "Île du Souffle Azuré", es: "Isla del Aliento Azul", ru: "Остров лазурного дыхания", pt: "Ilha do Sopro Azul", ja: "青い息の島", ko: "푸른 숨의 섬" },
  "Chalice of Muspel": { en: "Chalice of Muspel", de: "Kelch von Muspel", fr: "Calice de Muspel", es: "Cáliz de Muspel", ru: "Чаша Мусфеля", pt: "Cálice de Muspel", ja: "ムスフェルの聖杯", ko: "무스펠의 성배" },
  "Mirror of Scarlet Desire": { en: "Mirror of Scarlet Desire", de: "Roter Spiegel des Verlangens", fr: "Miroir de l'Affection Rouge", es: "Espejo de Deseo Rojo", ru: "Красное зеркало тяготения", pt: "Espelho do Afeto Escarlate", ja: "赤い恋心の鏡", ko: "붉은 연심의 거울" },
  "Nightmare Altar": { en: "Nightmare Altar", de: "Altar der Albträume", fr: "Autel des Cauchemars", es: "Altar de Pesadilla", ru: "Алтарь кошмара", pt: "Altar do Pesadelo", ja: "悪夢の祭壇", ko: "악몽의 제단" },
  "Tyrant's Hideout": { en: "Tyrant's Hideout", de: "Versteck des Tyrannen", fr: "Repaire du Tyran", es: "Escondite del Tirano", ru: "Убежище тирана", pt: "Esconderijo do Tirano", ja: "暴君の隠れ家", ko: "폭군의 은신처" },
  "Sanctum of Loathing": { en: "Sanctum of Loathing", de: "Sanktuarium des Hasses", fr: "Sanctuaire de la Haine", es: "Sagrario del Odio", ru: "Святилище ненависти", pt: "Sacrário do Ódio", ja: "憎悪の聖所", ko: "증오의 성소" },
  "Depository of Fates": { en: "Depository of Fates", de: "Kammer der Laufbahn", fr: "Dépôt des Trajectoires", es: "Depósito de Trayectoria", ru: "Хранилище траекторий", pt: "Depósito de Trajetórias", ja: "軌跡保管所", ko: "궤적 보관소" },
  "Forgotten Repository": { en: "Forgotten Repository", de: "Vergessener Speicher", fr: "Entrepôt Oublié", es: "Repositorio Olvidado", ru: "Забытый тайник", pt: "Repositório Esquecido", ja: "忘れられた保存庫", ko: "잊힌 저장소" },
  "Krao Cave (Conquest)": { en: "Krao Cave (Conquest)", de: "Kraohöhle (Eroberung)", fr: "Grotte de Krao (Conquête)", es: "Cueva de Krao (Conquista)", ru: "Пещера крао (Завоевание)" },
  "Urugugu Canyon (Conquest)": { en: "Urugugu Canyon (Conquest)", de: "Uruguguschlucht (Eroberung)", fr: "Canyon Urugugu (Conquête)", es: "Cañón de Urugugu (Conquista)", ru: "Ущелье ауругу (Завоевание)" },
  "Fire Temple (Conquest)": { en: "Fire Temple (Conquest)", de: "Feuertempel (Eroberung)", fr: "Temple Divin du Feu (Conquête)", es: "Templo de Fuego (Conquista)", ru: "Храм огня (Завоевание)" },
  "Draupnir (Conquest)": { en: "Draupnir (Conquest)", de: "Draupnir (Eroberung)", fr: "Draupnir (Conquête)", es: "Draupnir (Conquista)", ru: "Драупнир (Завоевание)" },
  "Vakron Sky Island (Conquest)": { en: "Vakron Sky Island (Conquest)", de: "Vakrons Luftinsel (Eroberung)", fr: "Île Céleste de Vakron (Conquête)", es: "Isla Aérea de Vakron (Conquista)", ru: "Парящий остров Вакрона (Завоевание)" },
  "Ferocious Horn Den (Conquest)": { en: "Ferocious Horn Den (Conquest)", de: "Grimmhornhöhle (Eroberung)", fr: "Grotte de la Corne Féroce (Conquête)", es: "Caverna del Cuerno Feroz (Conquista)", ru: "Логово Свирепого Рога (Завоевание)" },
  "Krao Cave (Conquest, Hard)": { en: "Krao Cave (Conquest, Hard)", de: "Kraohöhle (Eroberung, Schwer)", fr: "Grotte de Krao (Conquête, Difficile)", es: "Cueva de Krao (Conquista, Difícil)", ru: "Пещера крао (Завоевание, Сложный)" },
  "Urugugu Canyon (Conquest, Hard)": { en: "Urugugu Canyon (Conquest, Hard)", de: "Uruguguschlucht (Eroberung, Schwer)", fr: "Canyon Urugugu (Conquête, Difficile)", es: "Cañón de Urugugu (Conquista, Difícil)", ru: "Ущелье ауругу (Завоевание, Сложный)" },
  "Fire Temple (Conquest, Hard)": { en: "Fire Temple (Conquest, Hard)", de: "Feuertempel (Eroberung, Schwer)", fr: "Temple Divin du Feu (Conquête, Difficile)", es: "Templo de Fuego (Conquista, Difícil)", ru: "Храм огня (Завоевание, Сложный)" },
  "Draupnir (Conquest, Hard)": { en: "Draupnir (Conquest, Hard)", de: "Draupnir (Eroberung, Schwer)", fr: "Draupnir (Conquête, Difficile)", es: "Draupnir (Conquista, Difícil)", ru: "Драупнир (Завоевание, Сложный)" },
  "Vakron Sky Island (Conquest, Hard)": { en: "Vakron Sky Island (Conquest, Hard)", de: "Vakrons Luftinsel (Eroberung, Schwer)", fr: "Île Céleste de Vakron (Conquête, Difficile)", es: "Isla Aérea de Vakron (Conquista, Difícil)", ru: "Парящий остров Вакрона (Завоевание, Сложный)" },
  "Ferocious Horn Den (Conquest, Hard)": { en: "Ferocious Horn Den (Conquest, Hard)", de: "Grimmhornhöhle (Eroberung, Schwer)", fr: "Grotte de la Corne Féroce (Conquête, Difficile)", es: "Caverna del Cuerno Feroz (Conquista, Difícil)", ru: "Логово Свирепого Рога (Завоевание, Сложный)" },
  "Cradle of Nihility (Conquest)": { en: "Cradle of Nihility (Conquest)", de: "Wiege des Nichts (Eroberung)", fr: "Berceau du Néant (Conquête)", es: "Cuna de la Nada (Conquista)", ru: "Колыбель небытия (Завоевание)", pt: "Berço do Vazio (Conquista)", ja: "無の揺りかご (征服)", ko: "무의 요람 (정복)" },
  "Cradle of Nihility (Conquest, Hard)": { en: "Cradle of Nihility (Conquest, Hard)", de: "Wiege des Nichts (Eroberung, Schwer)", fr: "Berceau du Néant (Conquête, Difficile)", es: "Cuna de la Nada (Conquista, Difícil)", ru: "Колыбель небытия (Завоевание, Сложный)", pt: "Berço do Vazio (Conquista, Difícil)", ja: "無の揺りかご (征服, 難しい)", ko: "무의 요람 (정복, 어려움)" },
  "Dying Dramata's Nest (Conquest)": { en: "Dying Dramata's Nest (Conquest)", de: "Nest des Toten Dramatha (Eroberung)", fr: "Nid du Dramata Mort (Conquête)", es: "Nido del Dramata Muerto (Conquista)", ru: "Гнездо мертвой драматы (Завоевание)", pt: "Ninho de Dramata Morto (Conquista)", ja: "死んだドラマタの巣 (征服)", ko: "죽은 드라마타의 둥지 (정복)" },
  "Dying Dramata's Nest (Conquest, Hard)": { en: "Dying Dramata's Nest (Conquest, Hard)", de: "Nest des Toten Dramatha (Eroberung, Schwer)", fr: "Nid du Dramata Mort (Conquête, Difficile)", es: "Nido del Dramata Muerto (Conquista, Difícil)", ru: "Гнездо мертвой драматы (Завоевание, Сложный)", pt: "Ninho de Dramata Morto (Conquista, Difícil)", ja: "死んだドラマタの巣 (征服, 難しい)", ko: "죽은 드라마타의 둥지 (정복, 어려움)" },
  "Blades Hideout (Layer II)": { en: "Blades Hideout (Layer II)", de: "Versteck der Klingenlegion (Traumebene II)", fr: "Repaire du Clan des Lames (Strate du Cauchemar II)", es: "Escondite de la Legión de la Cuchilla (Cámara onírica II)", ru: "Убежище клинков (Ярус Кошмара II)", pt: "Esconderijo das Lâminas (Camada Onírica II)", ja: "ブレイド団の隠れ家 (夢層II)", ko: "칼날단 은신처 (몽층 II)" },
  "Mutated Ulgorn": { en: "Mutated Ulgorn", de: "Mutierter Ulgorn", fr: "Ulgorn muté", es: "Ulgorn mutado", ru: "Мутировавший Ульгорн", pt: "Ulgorn Aberrante", ja: "変異したウルゴルン", ko: "변이된 울고른" },
  "Collapsed Oracle (Layer II)": { en: "Collapsed Oracle (Layer II)", de: "Eingestürzte Orakelstätte (Traumebene II)", fr: "Oracle Effondré (Strate du Cauchemar II)", es: "Oráculo Derrumbado (Cámara onírica II)", ru: "Рухнувший оракул (Ярус Кошмара II)", pt: "Oráculo Desmoronado (Camada Onírica II)", ja: "崩れた神託所 (夢層II)", ko: "무너진 신탁소 (몽층 II)" },
  "Soulreaper Rathman": { en: "Soulreaper Rathman", de: "Seelenernter Rathman", fr: "Rathman le faucheur d'âmes", es: "Segador de almas Rathman", ru: "Пожинатель душ Ратман", pt: "Ceifador de Almas Rathman", ja: "魂の収穫者ラトマン", ko: "영혼수확자 라트만" },
  "Aullaeu Altar (Layer II)": { en: "Aullaeu Altar (Layer II)", de: "Aulaualtar (Traumebene II)", fr: "Autel d'Aullaeu (Strate du Cauchemar II)", es: "Altar de Aullaeu (Cámara onírica II)", ru: "Алтарь ауллау (Ярус Кошмара II)", pt: "Altar Aullaeu (Camada Onírica II)", ja: "アウルラウ祭壇 (夢層II)", ko: "아울라우 제단 (몽층 II)" },
  "Sharp Aulak": { en: "Sharp Aulak", de: "Scharfaulak", fr: "Aulak tranchant", es: "Aulak afilado", ru: "Острый Улак", pt: "Aulak Pontudo", ja: "鋭いウラク", ko: "날카로운 울라크" },
  "Coastal Cave (Layer II)": { en: "Coastal Cave (Layer II)", de: "Küstenhöhle (Traumebene II)", fr: "Grotte Côtière (Strate du Cauchemar II)", es: "Cueva Costera (Cámara onírica II)", ru: "Прибрежная пещера (Ярус Кошмара II)", pt: "Caverna Costeira (Camada Onírica II)", ja: "海岸洞窟 (夢層II)", ko: "해안 동굴 (몽층 II)" },
  "Sealed Sura": { en: "Sealed Sura", de: "Versiegelter Sura", fr: "Sura scellé", es: "Sura sellado", ru: "Запечатанный сура", pt: "Sura Selado", ja: "封印された修羅", ko: "봉인된 수라" },
  "Illusion Hideout (Layer II)": { en: "Illusion Hideout (Layer II)", de: "Versteck der Illusion (Traumebene II)", fr: "Repaire des Illusions (Strate du Cauchemar II)", es: "Escondite Ilusorio (Cámara onírica II)", ru: "Убежище иллюзий (Ярус Кошмара II)", pt: "Esconderijo da Ilusão (Camada Onírica II)", ja: "幻影の隠れ家 (夢層II)", ko: "환영의 은신처 (몽층 II)" },
  "Enraged Reda": { en: "Enraged Reda", de: "Wütende Reda", fr: "Reda enragée", es: "Reda iracunda", ru: "Разъяренная Леда", pt: "Reda Furiosa", ja: "怒りのレダ", ko: "분노한 레다" },
  "Dranactus Underkeep (Layer II)": { en: "Dranactus Underkeep (Layer II)", de: "Verlies von Dranactus (Traumebene II)", fr: "Prison Souterraine de Dranactus (Strate du Cauchemar II)", es: "Prisión Subterránea de Dranactus (Cámara onírica II)", ru: "Подземная тюрьма Дранактуса (Ярус Кошмара II)", pt: "Calabouço de Dranactus (Camada Onírica II)", ja: "ドラナクタスの地下牢獄 (夢層II)", ko: "드라낙투스 지하감옥 (몽층 II)" },
  "Warden Santras": { en: "Warden Santras", de: "Gefängniswärter Santras", fr: "Santras le gardien de prison", es: "Alcaide Santras", ru: "Тюремщик Сантрас", pt: "Carcereiro Santras", ja: "刑務官サントラス", ko: "교도관 산트라스" },
  "Ardus Shrine (Layer II)": { en: "Ardus Shrine (Layer II)", de: "Ardustempel (Traumebene II)", fr: "Temple Divin d'Ardus (Strate du Cauchemar II)", es: "Templo Divino de Ardus (Cámara onírica II)", ru: "Храм Элдес (Ярус Кошмара II)", pt: "Templo Divino de Ardus (Camada Onírica II)", ja: "エルデス神殿 (夢層II)", ko: "엘데스 신전 (몽층 II)" },
  "Kaisinel's Illusion": { en: "Kaisinel's Illusion", de: "Kaisinels Illusion", fr: "Illusion de Kaisinel", es: "Ilusión de Kaisinel", ru: "Иллюзия Кайсинеля", pt: "Ilusão de Kaisinel", ja: "カイジネルの幻影", ko: "카이시넬의 환영" },
  "Root Cellar": { en: "Root Cellar", de: "Wurzelspeicher", fr: "Réserve des Racines", es: "Bodega de la Raíz", ru: "Тайник корней", pt: "Repositório da Raiz", ja: "根の貯蔵庫", ko: "뿌리 저장고" },
  "Dranactus Underkeep": { en: "Dranactus Underkeep", de: "Verlies von Dranactus", fr: "Prison Souterraine de Dranactus", es: "Prisión Subterránea de Dranactus", ru: "Подземная тюрьма Дранактуса", pt: "Calabouço de Dranactus", ja: "ドラナクタスの地下牢獄", ko: "드라낙투스 지하감옥" },
  "Root of the Sacred Tree": { en: "Root of the Sacred Tree", de: "Wurzel des Heiligenbaums", fr: "Racines de l'Arbre Sacré", es: "Raíces del Árbol Sagrado", ru: "Корни священного дерева", pt: "Raiz da Árvore Sagrada", ja: "聖樹の根", ko: "성수의 뿌리" },
  "Crypt": { en: "Crypt", de: "Gruft", fr: "Crypte", es: "Cripta", ru: "Подземный склеп", pt: "Câmara de Pedra Subterrânea", ja: "地下の石室", ko: "지하 석실" },
  "Destruction Archon Underground Fortress": { en: "Destruction Archon Underground Fortress", de: "Untergrundfeste der Zerstörungsarchonen", fr: "Forteresse Souterraine de l'Archon de Destruction", es: "Fortaleza Subterránea de Akan de Destrucción", ru: "Подземная крепость аканов разрушения", pt: "Fortaleza Subterrânea do Arconte da Destruição", ja: "破壊のアルコンの地下要塞", ko: "파괴의 아칸 지하요새" },
  "Blades Hideout": { en: "Blades Hideout", de: "Versteck der Klingenlegion", fr: "Repaire du Clan des Lames", es: "Escondite de la Legión de la Cuchilla", ru: "Убежище клинков", pt: "Esconderijo das Lâminas", ja: "ブレイド団の隠れ家", ko: "칼날단 은신처" },
  "Impetusium": { en: "Impetusium", de: "Impetusium", fr: "Impetusium", es: "Impetusium", ru: "Имфетиус", pt: "Impetusium", ja: "インペトシウム", ko: "임페투시움" },
  "Gatekeeper Pinopi": { en: "Gatekeeper Pinopi", de: "Torwächter Pinopi", fr: "Pinopi le gardien des portes", es: "Portero Pinopi", ru: "Привратник пинопи", pt: "Porteiro Pinopi", ja: "門番ピノピ", ko: "문지기 피노피" },
  "Furious Feruk": { en: "Furious Feruk", de: "Rasender Feruk", fr: "Feruk furieux", es: "Feruk frenético", ru: "Бешеный Ферк", pt: "Feruk em Frenesi", ja: "狂暴なフェルク", ko: "광폭한 페르크" },
  "Fafnir's Poison Blood": { en: "Fafnir's Poison Blood", de: "Fafnirs Giftblut", fr: "Sang toxique de Fafnir", es: "Sangre venenosa de Fafnir", ru: "Ядокров Фафнира", pt: "Sangue Venenoso de Fafnir", ja: "ファフニールの毒血", ko: "파프니르의 독혈" },
  "Wraith Giselle": { en: "Wraith Giselle", de: "Geist Giselle", fr: "Giselle le spectre hostile", es: "Espectro Giselle", ru: "Призрак Жизели", pt: "Espectro Giselle", ja: "亡霊ジゼル", ko: "망령 지젤" },
  "Fortress Guardian Notun": { en: "Fortress Guardian Notun", de: "Festenhüter Notun", fr: "Notun le gardien de la Forteresse", es: "Protector de la fortaleza Notun", ru: "Хранитель крепости Нотун", pt: "Guardião da Fortaleza Notun", ja: "要塞の守護者ノトゥン", ko: "요새 수호자 노툰" },
  "Mutated Gerod": { en: "Mutated Gerod", de: "Mutierter Gerod", fr: "Gerod muté", es: "Gerod mutado", ru: "Мутировавший Герод", pt: "Gerod Aberrante", ja: "変異したゲロード", ko: "변이된 게로드" },
  "Zikel's Apparition": { en: "Zikel's Apparition", de: "Zikels Schemen", fr: "Apparition de Zikel", es: "Ectoplasma de Zikel", ru: "Фантом Джикела", pt: "Aparição de Zikel", ja: "ジケルの思念体", ko: "지켈의 사념체" },
  "Chamber of the Dead": { en: "Chamber of the Dead", de: "Schlafstätte der Toten", fr: "Chambre du Mort", es: "Alcoba de los Muertos", ru: "Опочивальня мертвых", pt: "Dormitório dos Mortos", ja: "死者の寝室", ko: "죽은 자의 침실" },
  "Citadel of the Fallen Daeva": { en: "Citadel of the Fallen Daeva", de: "Zitadelle der gefallenen Daeva", fr: "Citadelle du Daeva déchu", es: "Ciudadela del Daeva Caído", ru: "Цитадель павших даэвов", pt: "Cidadela do Daeva Caído", ja: "堕落したディーヴァの城", ko: "타락한 데바의 성" },
  "Abyssal Horn Den": { en: "Abyssal Horn Den", de: "Abyss-Hornhöhle", fr: "Antre de la Corne abyssale", es: "Guarida del Cuerno Abismal", ru: "Логово рога Бездны", pt: "Covil do Chifre do Abismo", ja: "深淵の角岩窟", ko: "심연의 뿔 암굴" },
  "Pure Spring": { en: "Pure Spring", de: "Quelle der Reinheit", fr: "Fontaine de Pureté", es: "Manantial de Pureza", ru: "Источник чистоты", pt: "Fonte da Pureza", ja: "純粋の泉", ko: "순수의 샘" },
  "Cave of the Stranded": { en: "Cave of the Stranded", de: "Höhle der Gestrandeten", fr: "Grotte des Naufragés", es: "Cueva de los Varados", ru: "Пещера заточенных", pt: "Caverna dos Abandonados", ja: "帰れぬ者の洞窟", ko: "돌아가지 못한 자의 동굴" },
  "Defunct Creion Laboratory": { en: "Defunct Creion Laboratory", de: "Aufgegebene Versuchsstätte der Creion", fr: "Laboratoire Creion désaffecté", es: "Laboratorio de Creion abandonado", ru: "Заброшенная лаборатория крейонов", pt: "Laboratório Creion Desativado", ja: "失敗したクレイオン実験室", ko: "실패한 크레이온 실험실" },
  "Fallen Haven": { en: "Fallen Haven", de: "Gefallene Zuflucht", fr: "Paradis perdu", es: "Refugio Caído", ru: "Павшее пристанище", pt: "Abrigo Caído", ja: "荒廃した安息所", ko: "스러진 안식처" },
  "Filthy Cave": { en: "Filthy Cave", de: "Schmutzige Höhle", fr: "Grotte souillée", es: "Cueva Mugrienta", ru: "Грязная пещера", pt: "Caverna Imunda", ja: "汚い洞窟", ko: "지저분한 동굴" },
  "Cave of the Exiled Ones": { en: "Cave of the Exiled Ones", de: "Höhle der Verbannten", fr: "Grotte des Exilés", es: "Cueva de los Exiliados", ru: "Пещера изгнанников", pt: "Caverna dos Exilados", ja: "追放された者たちの洞窟", ko: "쫓겨난 자들의 굴" },
  "Ruthilis of Pain": { en: "Ruthilis of Pain", de: "Ruthilis des Schmerzes", fr: "Ruthilis de la douleur", es: "Ruthilis del dolor", ru: "Руталис боли", pt: "Ruthilis da Dor", ja: "苦痛のルタリス", ko: "고통의 루탈리스" },
  "Siliator of Deceit": { en: "Siliator of Deceit", de: "Siliator der Täuschung", fr: "Siliator du mensonge", es: "Siliator de falsedad", ru: "Силиатор лжи", pt: "Siliator da Falsidade", ja: "偽りのシリアトール", ko: "거짓의 실리아토르" },
  "Talisra of the Void": { en: "Talisra of the Void", de: "Talisra der Leere", fr: "Talisra du Néant", es: "Talisra del vacío", ru: "Талира пустоты", pt: "Talisra do Vazio", ja: "空虚のターリスラ", ko: "공허의 탈리스라" },
  "Thamon": { en: "Thamon", de: "Thamon", fr: "Thamon", es: "Thamon", ru: "Тамон", pt: "Thamon", ja: "タモン", ko: "타몬" },
  "Tiere": { en: "Tiere", de: "Tière", fr: "Tiere", es: "Tiere", ru: "Тие", pt: "Tiere", ja: "ティエ", ko: "티에" },
  "Vakron": { en: "Vakron", de: "Vakron", fr: "Vakron", es: "Vakron", ru: "Вакрон", pt: "Vakron", ja: "バクロン", ko: "바크론" },
  "Awakened Alturadon": { en: "Awakened Alturadon", de: "Erwachter Althuradon", fr: "Alturadon éveillé", es: "Alturadon despierto", ru: "Пробудившийся Альтурадон", pt: "Alturadon Desperto", ja: "目覚めたアルタラドン", ko: "깨어난 알투라돈" },
  "Expanding Xyrepe": { en: "Expanding Xyrepe", de: "Expandierender Zairpe", fr: "Zairpe expansif", es: "Zairpe efusivo", ru: "Разбухший Заиреф", pt: "Xyrepe em Dilatação", ja: "膨張するザイルフェ", ko: "팽창하는 자이르페" },
  "Wise Baumnute": { en: "Wise Baumnute", de: "Weiser Baumnut", fr: "Baumnute le sage", es: "Baumnut prudente", ru: "Мудрый Ваумнут", pt: "Baumunt Prudente", ja: "賢明なバウムヌート", ko: "현명한 바움누트" },
  "Leader Korin": { en: "Leader Korin", de: "Anführer Korin", fr: "Chef Korin", es: "Korin líder", ru: "Вождь Корин", pt: "Líder Korin", ja: "リーダー コーリン", ko: "우두머리 코린" },
  "Eloen": { en: "Eloen", de: "Eloen", fr: "Eloen", es: "Eloen", ru: "Элойн", pt: "Eloen", ja: "エルロエン", ko: "엘로엔" },
  "Afflicted Bakarma": { en: "Afflicted Bakarma", de: "Gequälter Bakarma", fr: "Bakarma tourmenté", es: "Bakarma agonizante", ru: "Мучающийся Бакрам", pt: "Bakarma Agonizado", ja: "苦悩するヴォカルマ", ko: "고뇌하는 바카르마" },
  "Multiverse Veltiras": { en: "Multiverse Veltiras", de: "Veltiras der Multidimension", fr: "Veltiras multidimensionnelle", es: "Veltiras multidimensional", ru: "Белтирас иных измерений", pt: "Veltiras Multidimensional", ja: "多次元のベルティラス", ko: "다차원의 벨티라스" },
  "Solemn Valkan": { en: "Solemn Valkan", de: "Ehrwürdiger Valkan", fr: "Balkan solennel", es: "Valkan solemne", ru: "Суровый Валкан", pt: "Valkan Solene", ja: "厳粛なバルカン", ko: "엄숙한 발칸" },
  "Basilus the False": { en: "Basilus the False", de: "Basilus der Falsche", fr: "Basilus le fourbe", es: "Basilus, el Falso", ru: "Базилус Лживый", pt: "Basilus, o Falso", ja: "偽悪のバチルス", ko: "위악의 바실루스" },
  "Forbidden Hexbeast Griosa": { en: "Forbidden Hexbeast Griosa", de: "Verbotene Hexbestie Griosa", fr: "Griosa, la bête maudite", es: "Griosa, la Bestia Prohibida de Hex", ru: "Запретный зверь-чернокнижник Гриоса", pt: "Griosa, Hexafera Proibida", ja: "禁忌の魔獣グリオサ", ko: "금기의 마수 그리오사" },
  "Willful Turgen": { en: "Willful Turgen", de: "Willensstarker Turgen", fr: "Turgen l'Indomptable", es: "Turgen, el Obstinado", ru: "Своевольный Турген", pt: "Turgen Determinado", ja: "意志のトゥールゲン", ko: "의지의 투르겐" },
  "Broodkeeper Nayatman": { en: "Broodkeeper Nayatman", de: "Brutpflegerin Nayatman", fr: "Nayatman d'éclosion", es: "Incubador Nayatman", ru: "Наятман инкубации", pt: "Nayatman da Eclosão", ja: "孵化のナヤトマン", ko: "부화의 나야트만" },
  "Decaying Durvati": { en: "Decaying Durvati", de: "Korrumpierte Durvati", fr: "Durvati décomposée", es: "Durvati podrido", ru: "Гнилой Дурбати", pt: "Durvati Putrefata", ja: "腐敗したドゥルバティ", ko: "부패한 두르바티" },
  "Decaying Durvati (Specimen)": { en: "Decaying Durvati (Specimen)", de: "Korrumpierte Durvati (Exemplar)", fr: "Décomposé Durvati (spécimen)", es: "Durvati podrido (espécimen)", ru: "Гнилой Дурбати (образец)", pt: "Durvati Putrefata (Amostra)", ja: "腐敗したドゥルバティ(見本)", ko: "부패한 두르바티 (표본)" },
  "Durvati's Poison Fluid": { en: "Durvati's Poison Fluid", de: "Durvatis Gift", fr: "Venin de Durvati", es: "Ponzoña de Durvati", ru: "Ядовитая жидкость Дурбати", pt: "Veneno de Durvati", ja: "ドゥルバティの毒液", ko: "두르바티의 독액" },
  "Manager Nasium": { en: "Manager Nasium", de: "Verwalter Nasium", fr: "Administrateur Nasium", es: "Administrador Nasium", ru: "Управляющий Назиум", pt: "Gestor Nasium", ja: "管理者ナジウン", ko: "관리자 나지움" },
  "Mutated Malgerre": { en: "Mutated Malgerre", de: "Mutierter Malgerre", fr: "Malgerre altéré", es: "Malgerre mutado", ru: "Мутировавший Малгерре", pt: "Malgerre Aberrante", ja: "変異したマルゲル", ko: "변이된 말게르" },
  "Claudia": { en: "Claudia", de: "Claudia", fr: "Claudia", es: "Claudia", ru: "Клаудия", pt: "Claudia", ja: "クラウディア", ko: "클라우디아" },
  "Atiel": { en: "Atiel", de: "Atiel", fr: "Atiel", es: "Atiel", ru: "Атиэль", pt: "Atiel", ja: "アティエル", ko: "아티엘" },
  "Gelcos": { en: "Gelcos", de: "Gelcos", fr: "Gelcos", es: "Gelcos", ru: "Гелькос", pt: "Gelcos", ja: "ガルコス", ko: "겔코스" },
  "Nazmun": { en: "Nazmun", de: "Nazmun", fr: "Nazmun", es: "Nazmun", ru: "Назмун", pt: "Nazmun", ja: "ナズムン", ko: "나즈문" },
  "Phantasmal Lakshmi": { en: "Phantasmal Lakshmi", de: "Phantom-Lakshmi", fr: "Lakshmi onirique", es: "Lakshmi de ensueño", ru: "Лакшми видения", pt: "Lakshmi Onírica", ja: "夢幻のラクシュミ", ko: "몽환의 라크슈미" },
  "Predator Saraswati": { en: "Predator Saraswati", de: "Verschlinger Saraswati", fr: "Saraswati le Prédateur", es: "Saraswati depredador", ru: "Хищница Сарасвати", pt: "Predador Saraswati", ja: "捕食者サラスワティ", ko: "포식자 사라스와티" },
  "Transcendent Bakarma": { en: "Transcendent Bakarma", de: "Transzendierter Bakarma", fr: "Bakarma transcendé", es: "Bakarma trascendido", ru: "Возвышенный Бакрам", pt: "Bakarma Transcendido", ja: "超越したヴォカルマ", ko: "초월한 바카르마" },
  "Black Blood Blatt": { en: "Black Blood Blatt", de: "Schwarzblut-Blat", fr: "Blat au sang noir", es: "Blatt de sangre negra", ru: "Блат черной крови", pt: "Blat de Sangue Negro", ja: "黒血ブラット", ko: "검은 피 블라트" },
  "Devouring Klawfly": { en: "Devouring Klawfly", de: "Schwelgender Klawfly", fr: "Klawfly prédateur", es: "Klawra devorador", ru: "Пожирающий Ньютра", pt: "Neuthra Devorador", ja: "捕食するニュートラ", ko: "포식하는 뉴트라" },
  "Surveillance Device": { en: "Surveillance Device", de: "Überwachungsapparat", fr: "Dispositif de surveillance", es: "Dispositivo de vigilancia", ru: "Устройство наблюдения", pt: "Dispositivo de Vigilância", ja: "監視装置", ko: "감시 장치" },
  "Terminator Bargott": { en: "Terminator Bargott", de: "Polymerbargott", fr: "Bargott polymère", es: "Bargott polímero", ru: "Полимерный Багот", pt: "Bargott Polímero", ja: "重合体バゴット", ko: "중합체 바고트" },
  "Dhakan": { en: "Dhakan", de: "Dhakan", fr: "Dhakan", es: "Dhakan", ru: "Дхакан", pt: "Dhakan", ja: "ダカン", ko: "다칸" },
  "Gargaum": { en: "Gargaum", de: "Gargaum", fr: "Gargaum", es: "Gargaum", ru: "Гаргаум", pt: "Gargaum", ja: "ガルガウム", ko: "가르가움" },
  "Kapu": { en: "Kapu", de: "Kapu", fr: "Kapu", es: "Kapu", ru: "Капу", pt: "Kapu", ja: "カープ", ko: "카푸" },
  "Revenant Tifus": { en: "Revenant Tifus", de: "Rachegeist Tifus", fr: "Tifus revenant", es: "Aparición de Tifus", ru: "Мстительный дух Тифус", pt: "Espectro Retornado Tifus", ja: "怨魂ティプス", ko: "원혼 티푸스" },
  "Filthy Grollack": { en: "Filthy Grollack", de: "Schmutziger Grollack", fr: "Grollack le crasseux", es: "Grollack mugriento", ru: "Гроллак-грязнуля", pt: "Grollack Imundo", ja: "汚いグロラック", ko: "지저분한 그롤라크" },
  "Karlix": { en: "Karlix", de: "Karlix", fr: "Karlix", es: "Karlix", ru: "Карликс", pt: "Karlix", ja: "カリックス", ko: "칼릭스" },
  "Black Smoke Murute": { en: "Black Smoke Murute", de: "Schwarzrauch Murute", fr: "Murute de fumée noire", es: "Humo negro Murute", ru: "Мурт черного дыма", pt: "Murute da Fumaça Negra", ja: "黒煙モルト", ko: "검은연기 무르트" },
  "Kromede's Desire": { en: "Kromede's Desire", de: "Kromedes Gier", fr: "Désir de Kromede", es: "Ambición de Kromede", ru: "Желание Кромед", pt: "Desejo de Kromede", ja: "クロメデの欲望", ko: "크로메데의 욕망" },
  "Red Spark Ignus": { en: "Red Spark Ignus", de: "Rotflamme Ignus", fr: "Ignus de flamme rouge", es: "Fulgor rojo Ignus", ru: "Игнус красного языка пламени", pt: "Ignus da Chama Vermelha", ja: "赤い炎イグヌス", ko: "붉은불꽃 이그누스" },
  "Silver Blade Rotan": { en: "Silver Blade Rotan", de: "Silberklinge Rotan", fr: "Rotan à la lame d'argent", es: "Rotan de la cuchilla de plata", ru: "Серебряный рокан", pt: "Rotan da Lâmina Prateada", ja: "銀色の刃ロータン", ko: "은빛칼날 로탄" },
  "Enhanced Harcon": { en: "Enhanced Harcon", de: "Verstärkter Harcon", fr: "Harcon amélioré", es: "Harcon mejorado", ru: "Усиленный Харкон", pt: "Harcon Aprimorado", ja: "強化されたハルコン", ko: "강화된 하르콘" },
  "Neglected Gadioton": { en: "Neglected Gadioton", de: "Vergessener Gadioton", fr: "Gadioton délaissé", es: "Gadioton descuidado", ru: "Брошенный Гадиотон", pt: "Gadioton Abandonado", ja: "放置されたガディオトン", ko: "방치된 가디오톤" },
  "Ultimate Berk": { en: "Ultimate Berk", de: "Vollendete Berk", fr: "Berk accomplie", es: "Berk definitivo", ru: "Завершенная форма Берка", pt: "Berk em Forma Final", ja: "完成体ベルク", ko: "완성체 베르크" },
  "Ferocious Horn Nuakum": { en: "Ferocious Horn Nuakum", de: "Nuakum (Grimmhorn)", fr: "Nuakum à cornes féroces", es: "Nuakum del Cuerno Feroz", ru: "Нуакум свирепого рога", pt: "Nuakum do Chifre Feroz", ja: "獰猛な角ヌアクム", ko: "사나운 뿔 누아쿰" },
  "Necromancer Duanka": { en: "Necromancer Duanka", de: "Nekromantin Duanka", fr: "Duanka nécromancienne", es: "Duanka nigromante", ru: "Некромант Дванка", pt: "Necromante Duanka", ja: "降霊術士ドゥアンカ", ko: "강령술사 두안카" },
  "Shining Mau Totem": { en: "Shining Mau Totem", de: "Strahlendes Totem (Mau)", fr: "Totem Mau brillant", es: "Tótem de Mau brillante", ru: "Блестящий тотем оборотней", pt: "Totem Brilhante dos Licanos", ja: "光るライカン トーテム", ko: "빛나는 라이칸 토템" },
  "Watchdog Kwapo": { en: "Watchdog Kwapo", de: "Wachhund Kwapo", fr: "Kwapo le chien de garde", es: "Perro guardián Kwapo", ru: "Сторожевой пес Кухапу", pt: "Cão de Ataque Kwapo", ja: "番犬クハプ", ko: "번견 쿠하푸" },
  "Kromede's Desolation": { en: "Kromede's Desolation", de: "Kromedes Abgrund", fr: "Abîme de Kromede", es: "Abismo de Kromede", ru: "Пропасть Кромед", pt: "Desolação de Kromede", ja: "クロメデの深淵", ko: "크로메데의 심연" },
  "Ordeal of Love": { en: "Ordeal of Love", de: "Prüfung der Liebe", fr: "Épreuve de l'amour", es: "Prueba de amor", ru: "Испытание любви", pt: "Provação do Amor", ja: "愛の試練", ko: "사랑의 시련" },
  "Robstino": { en: "Robstino", de: "Robstino", fr: "Robstino", es: "Robstino", ru: "Робстино", pt: "Robstino", ja: "ロプスティノ", ko: "롭스티노" },
  "Rotar": { en: "Rotar", de: "Rotar", fr: "Lothar", es: "Rothar", ru: "Лотар", pt: "Lothar", ja: "ロータル", ko: "로타르" },
  "Blazing Guardian Sword": { en: "Blazing Guardian Sword", de: "Flammendes Hüterschwert", fr: "Épée du gardien flamboyante", es: "Espada guardiana llameante", ru: "Пылающий меч стража", pt: "Espada Guardiã Flamejante", ja: "炎火の守護剣", ko: "염화의 수호검" },
  "Iscariel": { en: "Iscariel", de: "Iscariel", fr: "Iscariel", es: "Iscariel", ru: "Искариэль", pt: "Iscariel", ja: "イスカリエル", ko: "이스카리엘" },
  "Kaldrix": { en: "Kaldrix", de: "Kaldrix", fr: "Kaldrix", es: "Kaldrix", ru: "Калдрикс", pt: "Kaldrix", ja: "カルドリックス", ko: "칼드릭스" },
  "Mutated Elite Chief": { en: "Mutated Elite Chief", de: "Mutierter Elitekommandant", fr: "Commandant d'élite mutant", es: "Jefe de élite mutado", ru: "Мутировавший элитный командир", pt: "Chefe de Elite Mutante", ja: "変異した精鋭指揮官", ko: "변이된 정예 지휘관" },
  "Divided Aponos": { en: "Divided Aponos", de: "Fragmentierter Aponos", fr: "Aponos entité fendue", es: "Aponos de fragmentación", ru: "Фрагмент Апноса", pt: "Entidade Fendida Aponos", ja: "分裂体アフォノス", ko: "분열체 아포노스" },
  "Glassvein": { en: "Glassvein", de: "Glassbane", fr: "Glassvein", es: "Glassvein", ru: "Глесбейн", pt: "Glassvein", ja: "グラスベイン", ko: "글래스베인" },
  "Nathara": { en: "Nathara", de: "Nathara", fr: "Nathara", es: "Nathara", ru: "Натхара", pt: "Nathara", ja: "ナトハラ", ko: "나트하라" },
  "Nazarak": { en: "Nazarak", de: "Nasarak", fr: "Nasarak", es: "Nasarak", ru: "Насарак", pt: "Nasarak", ja: "ナサラク", ko: "나사라크" },
  "Abyssal Wings Ketu": { en: "Abyssal Wings Ketu", de: "Abgrundsflügel Ketu", fr: "Ketu aux ailes d'Abîme", es: "Alas abismales Ketu", ru: "Крылья пропасти Кету", pt: "Asas Abissais Ketu", ja: "深淵の翼ケトゥ", ko: "심연의 날개 케투" },
  "Central Abyss Fusion Reactor": { en: "Central Abyss Fusion Reactor", de: "Zentraler Fusionsreaktor (Abgrund)", fr: "Réacteur à fusion central d'Abîme", es: "Reactor de fusión abismal central", ru: "Центральное ядро синтеза пропасти", pt: "Reator de Fusão Central Abissal", ja: "中央の深淵融合炉", ko: "중앙 심연 융합로" },
  "Eternal Ludra": { en: "Eternal Ludra", de: "Ludra der Ewigkeit", fr: "Ludra de perpétuité", es: "Ludra de la eternidad", ru: "Рудра веков", pt: "Ludra da Eternidade", ja: "永劫のルドラ", ko: "영겁의 루드라" },
  "Isolation Specialist Rahu": { en: "Isolation Specialist Rahu", de: "Rahu der Isolation", fr: "Rahu de la disjonction", es: "Rahu aislado", ru: "Раху разрыва", pt: "Rahu da Disjunção", ja: "離隔のラフ", ko: "이격의 라후" },
  "Featherstorm Duduri": { en: "Featherstorm Duduri", de: "Federsturmduduri", fr: "Duduri au barrage de plumes", es: "Duduri emplumado", ru: "Пернатый Дудури", pt: "Duduri da Chuva de Penas", ja: "羽根の砲火ドゥドゥリ", ko: "깃털포화 두두리" },
  "Watchful Raptor Dodori": { en: "Watchful Raptor Dodori", de: "Hellwachsamer Raubvogel Dodori", fr: "Dodori rapace aux yeux ouverts", es: "Dodori de corriente torrentosa despierto", ru: "Пробудившийся хищнокрыл Додори", pt: "Ave de Rapina Desperta Dodori", ja: "目を見開いた猛鳥ドドリ", ko: "눈 뜬 맹조 도도리" },
  "Water Spirit": { en: "Water Spirit", de: "Wassergeist", fr: "Esprit de l'eau", es: "Espíritu de agua", ru: "Дух воды", pt: "Espírito da Água", ja: "水の精霊", ko: "물의 정령" },
  "Lamiphedon": { en: "Lamiphedon", de: "Lamiphedon", fr: "Lamiphedon", es: "Lamiphedon", ru: "Ламифедон", pt: "Lamiphedon", ja: "ラミフェドン", ko: "라미페돈" },
  "Mau Boss Tshulaga": { en: "Mau Boss Tshulaga", de: "Anführer Tshulaga (Mau)", fr: "Shulag chef Mau", es: "Líder Mau Schlag", ru: "Лидер оборотней Шлаг", pt: "Shulag Chefe Licano", ja: "ライカン リーダー シュラグ", ko: "라이칸 우두머리 슐라그" },
  "Mau Sentry Soldier": { en: "Mau Sentry Soldier", de: "Wachsoldat (Mau)", fr: "Soldat de guet Mau", es: "Mau vigilante", ru: "Солдат-пограничник оборотней", pt: "Sentinela Licano", ja: "ライカン警戒兵士", ko: "라이칸 경계병사" },
  "Deep Sea Pydeon": { en: "Deep Sea Pydeon", de: "Pydeon der Tiefsee", fr: "Pydeon des profondeurs", es: "Pydeon del mar profundo", ru: "Пайдион пучины", pt: "Pydeon Abissal", ja: "深海のパイディオン", ko: "심해의 파이디온" },
  "Singing Ellyde": { en: "Singing Ellyde", de: "Singende Ellyde", fr: "Ellyde chantant", es: "Ellyde del canto", ru: "Поющий Элайд", pt: "Ellyde Cantante", ja: "歌うエレイド", ko: "노래하는 엘라이드" },
  "Submerged Emon": { en: "Submerged Emon", de: "Versunkener Emon", fr: "Emon englouti", es: "Emon hundido", ru: "Затонувший Эмон", pt: "Emone Submerso", ja: "沈んだエモン", ko: "가라앉은 에몬" },
  "Menoch": { en: "Menoch", de: "Menox", fr: "Menox", es: "Menoch", ru: "Менокс", pt: "Menoch", ja: "メノックス", ko: "메녹스" },
  "Divine Auldor": { en: "Divine Auldor", de: "Heiliger Auldor", fr: "Auldor sacré", es: "Auldor sagrado", ru: "Священный Аулдор", pt: "Auldor Divino", ja: "神聖なアウルドール", ko: "신성한 아울도르" },
  "Guardian Captain Raur": { en: "Guardian Captain Raur", de: "Hüterhauptmann Raur", fr: "Raur le Capitaine de la garde", es: "Capitán de la Guardia Raur", ru: "Капитан охраны Лаур", pt: "Capitão Guardião Raur", ja: "守護隊長ラウル", ko: "수호대장 라우르" },
  "Judge Urahum": { en: "Judge Urahum", de: "Richter Urahum", fr: "Juge Urahum", es: "Juez Urahum", ru: "Судья Урахум", pt: "Juiz Urahum", ja: "審判者ウラフム", ko: "심판자 우라훔" },
};

// Instance photos, keyed by the English instance name. An instance with no entry just renders
// without a photo (icon()'s own onerror-remove handles a bad path the same way) - never guessed.
// Sources: in-game UI screenshots from the Fextralife wiki (the Expedition browser, so some HUD chrome
// survives the poster card's center-crop) and the reveal-article hero images of NCSoft's newsroom
// (about.ncsoft.com), each checked against the article's own text before use.
export const INSTANCE_IMAGES = {
  "Krao Cave": "/images/aion2/instances/krao-cave.webp",
  Draupnir: "/images/aion2/instances/draupnir.webp",
  "Urugugu Canyon": "/images/aion2/instances/urugugu-canyon.webp",
  "Vakron Sky Island": "/images/aion2/instances/vakron-sky-island.webp",
  "Fire Temple": "/images/aion2/instances/fire-temple.webp",
  "Ferocious Horn Den": "/images/aion2/instances/ferocious-horn-den.webp",
  "Cradle of Nihility": "/images/aion2/instances/cradle-of-nihility.webp",
  "Mirror of Scarlet Desire": "/images/aion2/instances/mirror-of-scarlet-desire.webp",
  "Chalice of Muspel": "/images/aion2/instances/chalice-of-muspel.webp",
  "Corroded Decontamination Facility": "/images/aion2/instances/corroded-decontamination-facility.webp",
  "Submerged Life Temple": "/images/aion2/instances/submerged-life-temple.webp",
  "Citadel of the Fallen Daeva": "/images/aion2/instances/citadel-of-the-fallen-daeva.webp",
  "Abyssal Horn Den": "/images/aion2/instances/abyssal-horn-den.webp",
  "Krao Cave (Conquest)": "/images/aion2/instances/krao-cave.webp",
  "Urugugu Canyon (Conquest)": "/images/aion2/instances/urugugu-canyon.webp",
  "Fire Temple (Conquest)": "/images/aion2/instances/fire-temple.webp",
  "Draupnir (Conquest)": "/images/aion2/instances/draupnir.webp",
  "Vakron Sky Island (Conquest)": "/images/aion2/instances/vakron-sky-island.webp",
  "Ferocious Horn Den (Conquest)": "/images/aion2/instances/ferocious-horn-den.webp",
  "Krao Cave (Conquest, Hard)": "/images/aion2/instances/krao-cave.webp",
  "Urugugu Canyon (Conquest, Hard)": "/images/aion2/instances/urugugu-canyon.webp",
  "Fire Temple (Conquest, Hard)": "/images/aion2/instances/fire-temple.webp",
  "Draupnir (Conquest, Hard)": "/images/aion2/instances/draupnir.webp",
  "Vakron Sky Island (Conquest, Hard)": "/images/aion2/instances/vakron-sky-island.webp",
  "Ferocious Horn Den (Conquest, Hard)": "/images/aion2/instances/ferocious-horn-den.webp",
  "Cradle of Nihility (Conquest)": "/images/aion2/instances/cradle-of-nihility.webp",
  "Cradle of Nihility (Conquest, Hard)": "/images/aion2/instances/cradle-of-nihility.webp",
  "Dying Dramata's Nest (Conquest)": "/images/aion2/instances/dying-dramata-s-nest.webp",
  "Dying Dramata's Nest (Conquest, Hard)": "/images/aion2/instances/dying-dramata-s-nest.webp",
  "Root Cellar": "/images/aion2/bosses/pinopi.webp",
  "Dranactus Underkeep": "/images/aion2/bosses/feruk.webp",
  "Root of the Sacred Tree": "/images/aion2/bosses/fafnirs-giftblut.webp",
  "Crypt": "/images/aion2/bosses/geist-giselle.webp",
  "Destruction Archon Underground Fortress": "/images/aion2/bosses/festenhueter-notun.webp",
  "Blades Hideout": "/images/aion2/bosses/mutierter-gerod.webp",
  "Impetusium": "/images/aion2/bosses/zikels-schemen.webp",
  "Shattered Arkanis": "/images/aion2/instances/shattered-arkanis.webp",
  "Deus Research Base": "/images/aion2/instances/deus-research-base.webp",
  "Sanctum of Loathing": "/images/aion2/instances/sanctum-of-loathing.webp",
  // Ascension Rite instances (the game's dungeon shots, un-squeezed to 16:9):
  "Nightmare Altar": "/images/aion2/instances/nightmare-altar.webp",
  "Tyrant's Hideout": "/images/aion2/instances/tyrants-hideout.webp",
  "Depository of Fates": "/images/aion2/instances/depository-of-fates.webp",
  "Forgotten Repository": "/images/aion2/instances/forgotten-repository.webp",
  "Chamber of the Dead": "/images/aion2/instances/chamber-of-the-dead.webp",
  // Client backgrounds (UT_BG_*BG_*), un-squeezed from 1:1 to 16:9:
  "Consumed Deus Research Base": "/images/aion2/instances/consumed-deus-research-base.webp",
  "Azure Breath Island": "/images/aion2/instances/azure-breath-island.webp",
  "Dying Dramata's Nest": "/images/aion2/instances/dying-dramata-s-nest.webp",
  "Hall of Illusion": "/images/aion2/instances/hall-of-illusion.webp",
  "Abyssal Forge: Ludra": "/images/aion2/instances/abyssal-forge-ludra.webp",
  "Abyssal Forge: Ludra (Hard)": "/images/aion2/instances/abyssal-forge-ludra.webp",
  "Abyssal Forge: Ludra (Easy)": "/images/aion2/instances/abyssal-forge-ludra.webp",
  "Noiran's Hidden Legacy": "/images/aion2/instances/noiran-s-hidden-legacy.webp",
  // World boss areas: landscapes from the client (Agit paintings / Abyss background):
  Verteron: "/images/aion2/instances/verteron.webp",
  Altgard: "/images/aion2/instances/altgard.webp",
  Abyss: "/images/aion2/instances/abyss.webp",
};

// Vertical position (object-position y) of each instance photo in the wide hero banner (16:9 photo, ~1:5 window): puts the boss/subject into view. Default centred.
export const INSTANCE_FOCUS = {
  "Vakron Sky Island": "50% 55%",
  "Consumed Deus Research Base": "50% 44%",
  "Azure Breath Island": "50% 73%",
  "Cradle of Nihility": "50% 48%",
  "Citadel of the Fallen Daeva": "50% 49%",
  "Dying Dramata's Nest": "50% 51%",
  "Draupnir": "50% 41%",
  "Fire Temple": "50% 43%",
  "Ferocious Horn Den": "50% 58%",
  "Krao Cave": "50% 43%",
  "Hall of Illusion": "50% 46%",
  "Urugugu Canyon": "50% 40%",
  "Corroded Decontamination Facility": "50% 36%",
  "Chalice of Muspel": "50% 39%",
  "Abyssal Forge: Ludra": "50% 32%",
  "Abyssal Forge: Ludra (Hard)": "50% 32%",
  "Abyssal Forge: Ludra (Easy)": "50% 32%",
  "Shattered Arkanis": "50% 50%",
  "Mirror of Scarlet Desire": "50% 30%",
  "Deus Research Base": "50% 53%",
  "Abyssal Horn Den": "50% 54%",
  "Noiran's Hidden Legacy": "50% 41%",
  "Submerged Life Temple": "50% 45%",
  "Krao Cave (Conquest)": "50% 43%",
  "Urugugu Canyon (Conquest)": "50% 40%",
  "Fire Temple (Conquest)": "50% 43%",
  "Draupnir (Conquest)": "50% 41%",
  "Vakron Sky Island (Conquest)": "50% 55%",
  "Ferocious Horn Den (Conquest)": "50% 58%",
  "Krao Cave (Conquest, Hard)": "50% 43%",
  "Urugugu Canyon (Conquest, Hard)": "50% 40%",
  "Fire Temple (Conquest, Hard)": "50% 43%",
  "Draupnir (Conquest, Hard)": "50% 41%",
  "Vakron Sky Island (Conquest, Hard)": "50% 55%",
  "Ferocious Horn Den (Conquest, Hard)": "50% 58%",
  "Cradle of Nihility (Conquest)": "50% 48%",
  "Cradle of Nihility (Conquest, Hard)": "50% 48%",
  "Dying Dramata's Nest (Conquest)": "50% 51%",
  "Dying Dramata's Nest (Conquest, Hard)": "50% 51%",
  Verteron: "50% 50%",
  Altgard: "50% 50%",
  Abyss: "50% 50%",
};

// Boss cards (360x200 / 720x400 for the older ones): the boss model standing in the instance scene. Conquest runs use the same names.
export const BOSS_CARDS = {
  "Warden Santras": "/images/aion2/bosses/cards/warden-santras.webp",
  "Kaisinel's Illusion": "/images/aion2/bosses/cards/kaisinels-illusion.webp",
  "Enraged Reda": "/images/aion2/bosses/cards/enraged-reda.webp",
  "Afflicted Bakarma": "/images/aion2/bosses/cards/afflicted-bakarma.webp",
  "Phantasmal Lakshmi": "/images/aion2/bosses/cards/phantasmal-lakshmi.webp",
  "Predator Saraswati": "/images/aion2/bosses/cards/predator-saraswati.webp",
  "Transcendent Bakarma": "/images/aion2/bosses/cards/transcendent-bakarma.webp",
  "Ferocious Horn Nuakum": "/images/aion2/bosses/cards/ferocious-horn-nuakum.webp",
  "Necromancer Duanka": "/images/aion2/bosses/cards/necromancer-duanka.webp",
  "Shining Mau Totem": "/images/aion2/bosses/cards/shining-mau-totem.webp",
  "Watchdog Kwapo": "/images/aion2/bosses/cards/watchdog-kwapo.webp",
  "Black Smoke Murute": "/images/aion2/bosses/cards/black-smoke-murute.webp",
  "Kromede's Desire": "/images/aion2/bosses/cards/kromedes-desire.webp",
  "Red Spark Ignus": "/images/aion2/bosses/cards/red-spark-ignus.webp",
  "Silver Blade Rotan": "/images/aion2/bosses/cards/silver-blade-rotan.webp",
  "Enhanced Harcon": "/images/aion2/bosses/cards/enhanced-harcon.webp",
  "Neglected Gadioton": "/images/aion2/bosses/cards/neglected-gadioton.webp",
  "Ultimate Berk": "/images/aion2/bosses/cards/ultimate-berk.webp",
  "Divine Auldor": "/images/aion2/bosses/cards/divine-auldor.webp",
  "Guardian Captain Raur": "/images/aion2/bosses/cards/guardian-captain-raur.webp",
  "Judge Urahum": "/images/aion2/bosses/cards/judge-urahum.webp",
  "Thamon": "/images/aion2/bosses/cards/thamon.webp",
  "Tiere": "/images/aion2/bosses/cards/tiere.webp",
  "Vakron": "/images/aion2/bosses/cards/vakron.webp",
  "Atiel": "/images/aion2/bosses/cards/atiel.webp",
  "Gelcos": "/images/aion2/bosses/cards/gelcos.webp",
  "Nazmun": "/images/aion2/bosses/cards/nazmun.webp",
  "Ruthilis of Pain": "/images/aion2/bosses/cards/ruthilis-of-pain.webp",
  "Siliator of Deceit": "/images/aion2/bosses/cards/siliator-of-deceit.webp",
  "Talisra of the Void": "/images/aion2/bosses/cards/talisra-of-the-void.webp",
  "Featherstorm Duduri": "/images/aion2/bosses/cards/featherstorm-duduri.webp",
  "Watchful Raptor Dodori": "/images/aion2/bosses/cards/watchful-raptor-dodori.webp",
  "Divided Aponos": "/images/aion2/bosses/cards/divided-aponos.webp",
  "Menoch": "/images/aion2/bosses/cards/menoch.webp",
  "Claudia": "/images/aion2/bosses/cards/claudia.webp",
  "Karlix": "/images/aion2/bosses/cards/karlix.webp",
  "Eloen": "/images/aion2/bosses/cards/eloen.webp",
  "Awakened Alturadon": "/images/aion2/bosses/cards/awakened-alturadon.webp",
  "Expanding Xyrepe": "/images/aion2/bosses/cards/expanding-xyrepe.webp",
  "Wise Baumnute": "/images/aion2/bosses/cards/wise-baumnute.webp",
  "Multiverse Veltiras": "/images/aion2/bosses/cards/multiverse-veltiras.webp",
  "Solemn Valkan": "/images/aion2/bosses/cards/solemn-valkan.webp",
  "Basilus the False": "/images/aion2/bosses/cards/basilus-the-false.webp",
  "Forbidden Hexbeast Griosa": "/images/aion2/bosses/cards/forbidden-hexbeast-griosa.webp",
  "Willful Turgen": "/images/aion2/bosses/cards/willful-turgen.webp",
  "Broodkeeper Nayatman": "/images/aion2/bosses/cards/broodkeeper-nayatman.webp",
  "Decaying Durvati": "/images/aion2/bosses/cards/decaying-durvati.webp",
  "Decaying Durvati (Specimen)": "/images/aion2/bosses/cards/decaying-durvati-specimen.webp",
  "Black Blood Blatt": "/images/aion2/bosses/cards/black-blood-blatt.webp",
  "Devouring Klawfly": "/images/aion2/bosses/cards/devouring-klawfly.webp",
  "Surveillance Device": "/images/aion2/bosses/cards/surveillance-device.webp",
  "Terminator Bargott": "/images/aion2/bosses/cards/terminator-bargott.webp",
  "Dhakan": "/images/aion2/bosses/cards/dhakan.webp",
  "Gargaum": "/images/aion2/bosses/cards/gargaum.webp",
  "Kapu": "/images/aion2/bosses/cards/kapu.webp",
  "Revenant Tifus": "/images/aion2/bosses/cards/revenant-tifus.webp",
  "Filthy Grollack": "/images/aion2/bosses/cards/filthy-grollack.webp",
  "Kromede's Desolation": "/images/aion2/bosses/cards/kromedes-desolation.webp",
  "Robstino": "/images/aion2/bosses/cards/robstino.webp",
  "Rotar": "/images/aion2/bosses/cards/rotar.webp",
  "Blazing Guardian Sword": "/images/aion2/bosses/cards/blazing-guardian-sword.webp",
  "Iscariel": "/images/aion2/bosses/cards/iscariel.webp",
  "Kaldrix": "/images/aion2/bosses/cards/kaldrix.webp",
  "Glassvein": "/images/aion2/bosses/cards/glassvein.webp",
  "Nathara": "/images/aion2/bosses/cards/nathara.webp",
  "Nazarak": "/images/aion2/bosses/cards/nazarak.webp",
  "Abyssal Wings Ketu": "/images/aion2/bosses/cards/abyssal-wings-ketu.webp",
  "Eternal Ludra": "/images/aion2/bosses/cards/eternal-ludra.webp",
  "Isolation Specialist Rahu": "/images/aion2/bosses/cards/isolation-specialist-rahu.webp",
  "Pure Water Spirit": "/images/aion2/bosses/cards/pure-water-spirit.webp",
  "Water Spirit": "/images/aion2/bosses/cards/water-spirit.webp",
  "Lamiphedon": "/images/aion2/bosses/cards/lamiphedon.webp",
  "Mau Boss Tshulaga": "/images/aion2/bosses/cards/mau-boss-tshulaga.webp",
  "Mau Brawler": "/images/aion2/bosses/cards/mau-brawler.webp",
  "Mau Mender": "/images/aion2/bosses/cards/mau-mender.webp",
  "Mau Sentry Soldier": "/images/aion2/bosses/cards/mau-sentry-soldier.webp",
  "Deep Sea Pydeon": "/images/aion2/bosses/cards/deep-sea-pydeon.webp",
  "Singing Ellyde": "/images/aion2/bosses/cards/singing-ellyde.webp",
  "Submerged Emon": "/images/aion2/bosses/cards/submerged-emon.webp",
  "Argo, the Spirit King": "/images/aion2/bosses/cards/argo-the-spirit-king.webp",
  "Watcher Kaira": "/images/aion2/bosses/cards/watcher-kaira.webp",
  "Guardian Lord Nahma": "/images/aion2/bosses/cards/guardian-lord-nahma.webp",
  "Executor Tamasa": "/images/aion2/bosses/cards/executor-tamasa.webp",
  "Executor Argo": "/images/aion2/bosses/cards/executor-argo.webp",
  "Executor Kaira": "/images/aion2/bosses/cards/executor-kaira.webp",
  "Enraged Guardian Lord Nahma": "/images/aion2/bosses/cards/enraged-guardian-lord-nahma.webp",
  "Turncoat Ducal": "/images/aion2/bosses/cards/turncoat-ducal.webp",
  "Executioner Dramos": "/images/aion2/bosses/cards/executioner-dramos.webp",
  "Ravager Marakha": "/images/aion2/bosses/cards/ravager-marakha.webp",
  "Bodyguard Teegant": "/images/aion2/bosses/cards/bodyguard-teegant.webp",
  "Black Tentacle Lawa": "/images/aion2/bosses/cards/black-tentacle-lawa.webp",
  "Phantasm Kasia": "/images/aion2/bosses/cards/phantasm-kasia.webp",
  "Centurion Demiros": "/images/aion2/bosses/cards/centurion-demiros.webp",
  "Divine Ansas": "/images/aion2/bosses/cards/divine-ansas.webp",
  "Scholar Aulla": "/images/aion2/bosses/cards/scholar-aulla.webp",
  "Eternal Gartua": "/images/aion2/bosses/cards/eternal-gartua.webp",
  "Silent Dartan": "/images/aion2/bosses/cards/silent-dartan-altgard.webp",
  "Soul Ruler Kashapa": "/images/aion2/bosses/cards/soul-ruler-kashapa-altgard.webp",
  "High Commander Lagta": "/images/aion2/bosses/cards/high-commander-lagta-altgard.webp",
  "Predator Garsan": "/images/aion2/bosses/cards/predator-garsan.webp",
  "High Overseer Nutah": "/images/aion2/bosses/cards/high-overseer-nutah.webp",
  "Desecrator Newbold": "/images/aion2/bosses/cards/desecrator-newbold.webp",
  "Specter Archon Axios": "/images/aion2/bosses/cards/specter-archon-axios.webp",
  "Addicted Hardirun": "/images/aion2/bosses/cards/addicted-hardirun.webp",
  "Executioner Barthien": "/images/aion2/bosses/cards/executioner-barthien.webp",
  "Veteran Shujakan": "/images/aion2/bosses/cards/veteran-shujakan.webp",
  "Visionary Karuka": "/images/aion2/bosses/cards/visionary-karuka.webp",
  "Immortal Gartua": "/images/aion2/bosses/cards/immortal-gartua.webp",
  "Lab Director Zylus": "/images/aion2/bosses/cards/lab-director-zylus.webp",
  "Overseer Gromkas": "/images/aion2/bosses/cards/overseer-gromkas.webp",
  "Prideful Atiel": "/images/aion2/bosses/cards/prideful-atiel.webp",
  "Leader Korin": "/images/aion2/bosses/cards/leader-korin.webp",
  "Manager Nasium": "/images/aion2/bosses/cards/manager-nasium.webp",
  "Mutated Malgerre": "/images/aion2/bosses/cards/mutated-malgerre.webp",
  "Askran": "/images/aion2/bosses/cards/askran.webp",
  "Mutated Elite Chief": "/images/aion2/bosses/cards/mutated-elite-chief.webp",
  "Central Abyss Fusion Reactor": "/images/aion2/bosses/cards/central-abyss-fusion-reactor.webp",
  "Arbellun": "/images/aion2/bosses/cards/arbellun.webp",
  "Gatekeeper Pinopi": "/images/aion2/bosses/cards/torwaechter-pinopi.webp",
  "Mutated Ulgorn": "/images/aion2/bosses/cards/mutated-ulgorn.webp",
  "Soulreaper Rathman": "/images/aion2/bosses/cards/soulreaper-rathman.webp",
  "Sharp Aulak": "/images/aion2/bosses/cards/sharp-aulak.webp",
  "Sealed Sura": "/images/aion2/bosses/cards/sealed-sura.webp",
  "Furious Feruk": "/images/aion2/bosses/cards/rasender-feruk.webp",
  "Fafnir's Poison Blood": "/images/aion2/bosses/cards/fafnirs-giftblut.webp",
  "Wraith Giselle": "/images/aion2/bosses/cards/geist-giselle.webp",
  "Fortress Guardian Notun": "/images/aion2/bosses/cards/festenhueter-notun.webp",
  "Mutated Gerod": "/images/aion2/bosses/cards/mutierter-gerod.webp",
  "Zikel's Apparition": "/images/aion2/bosses/cards/zikels-schemen.webp",
  "Neikel of the East": "/images/aion2/bosses/cards/neikel-of-the-east.webp",
  "Rotten Kutar": "/images/aion2/bosses/cards/rotten-kutar.webp",
  "Kernon of the West": "/images/aion2/bosses/cards/kernon-of-the-west.webp",
  "Kusan the Mad Gladiator": "/images/aion2/bosses/cards/kusan-the-mad-gladiator.webp",
  "Ritualist Garshim": "/images/aion2/bosses/cards/ritualist-garshim.webp",
  "Blooming Korin": "/images/aion2/bosses/cards/blooming-korin.webp",
  "Furious Saursus": "/images/aion2/bosses/cards/furious-saursus.webp",
  "Bloodfang Pnyn": "/images/aion2/bosses/cards/bloodfang-pnyn.webp",
  "Heretic Layla": "/images/aion2/bosses/cards/heretic-layla.webp",
  "Harvest Manager Moshav": "/images/aion2/bosses/cards/harvest-manager-moshav.webp",
  "Sentinel K'nash": "/images/aion2/bosses/cards/sentinel-knash.webp",
  "Forest Warrior Aullamu": "/images/aion2/bosses/cards/forest-warrior-aullamu.webp",
  "Chaser Taulo": "/images/aion2/bosses/cards/chaser-taulo.webp",
  "Researcher Setram": "/images/aion2/bosses/cards/researcher-setram.webp",
  "Melted Danar": "/images/aion2/bosses/cards/melted-danar.webp",
  "Black Warrior Aed": "/images/aion2/bosses/cards/black-warrior-aed.webp",
  "Faithful Rajit": "/images/aion2/bosses/cards/faithful-rajit.webp",
  "Berserker Vargor": "/images/aion2/bosses/cards/berserker-vargor.webp",
  "Blood Warrior Lannar": "/images/aion2/bosses/cards/blood-warrior-lannar.webp",
  "Deceiver Trid": "/images/aion2/bosses/cards/deceiver-trid.webp",
  "Blue Wave Kelpina": "/images/aion2/bosses/cards/blue-wave-kelpina.webp",
  "Advisor Resana": "/images/aion2/bosses/cards/advisor-resana.webp",
  "Special Operations Leader Linx": "/images/aion2/bosses/cards/special-operations-leader-linx.webp",
  "Drakan Battalion Weapon Guruta": "/images/aion2/bosses/cards/drakan-battalion-weapon-guruta.webp",
  "Dark Shadow Vishwada": "/images/aion2/bosses/cards/dark-shadow-vishwada.webp",
  "Sharp Shylak": "/images/aion2/bosses/cards/sharp-shylak.webp",
};

// Per-boss art (Nightmare bosses so far, cut from the in-game boss list); a boss without an entry falls back to its instance's photo.
export const BOSS_IMAGES = {
  "Warden Santras": "/images/aion2/bosses/warden-santras.webp",
  "Kaisinel's Illusion": "/images/aion2/bosses/kaisinels-illusion.webp",
  "Enraged Reda": "/images/aion2/bosses/enraged-reda.webp",
  "Gatekeeper Pinopi": "/images/aion2/bosses/pinopi.webp",
  "Mutated Ulgorn": "/images/aion2/bosses/mutated-ulgorn.webp",
  "Soulreaper Rathman": "/images/aion2/bosses/soulreaper-rathman.webp",
  "Sharp Aulak": "/images/aion2/bosses/sharp-aulak.webp",
  "Sealed Sura": "/images/aion2/bosses/sealed-sura.webp",
  "Furious Feruk": "/images/aion2/bosses/feruk.webp",
  "Fafnir's Poison Blood": "/images/aion2/bosses/fafnirs-giftblut.webp",
  "Wraith Giselle": "/images/aion2/bosses/geist-giselle.webp",
  "Fortress Guardian Notun": "/images/aion2/bosses/festenhueter-notun.webp",
  "Mutated Gerod": "/images/aion2/bosses/mutierter-gerod.webp",
  "Zikel's Apparition": "/images/aion2/bosses/zikels-schemen.webp",

  // World bosses (Verteron, Altgard, Abyss): the client's own Agit painting, whole figure on a blurred copy of itself (2400x340, boss centred at ~60% so the 64% object-position of cards and hero frames it).
  "Addicted Hardirun": "/images/aion2/bosses/mob-addshulack-05.webp",
  "Advisor Resana": "/images/aion2/bosses/mob-drakanelite-03-v01.webp",
  "Argo, the Spirit King": "/images/aion2/bosses/mob-eleking-01-v02.webp",
  "Berserker Vargor": "/images/aion2/bosses/mob-varg-03-v01.webp",
  "Black Tentacle Lawa": "/images/aion2/bosses/mob-nagaelite-05.webp",
  "Black Warrior Aed": "/images/aion2/bosses/mob-surawar-05-v02.webp",
  "Blood Warrior Lannar": "/images/aion2/bosses/mob-altknife-04-v02.webp",
  "Bloodfang Pnyn": "/images/aion2/bosses/mob-kalnifelite-01-v01.webp",
  "Blooming Korin": "/images/aion2/bosses/mob-coradon-01-v03.webp",
  "Blue Wave Kelpina": "/images/aion2/bosses/mob-waterele-04-v01.webp",
  "Bodyguard Teegant": "/images/aion2/bosses/mob-neuth-03.webp",
  "Centurion Demiros": "/images/aion2/bosses/mob-undead-01.webp",
  "Chaser Taulo": "/images/aion2/bosses/mob-owlelite-01-cv01.webp",
  "Dark Shadow Vishwada": "/images/aion2/bosses/mob-beritrad-03-v01.webp",
  "Deceiver Trid": "/images/aion2/bosses/mob-nornirvar-02-v02.webp",
  "Desecrator Newbold": "/images/aion2/bosses/mob-altknife-06.webp",
  "Divine Ansas": "/images/aion2/bosses/mob-guardit-03.webp",
  "Drakan Battalion Weapon Guruta": "/images/aion2/bosses/mob-beritrad-04-v01.webp",
  "Eternal Gartua": "/images/aion2/bosses/mob-gartua-01-v02.webp",
  "Executioner Barthien": "/images/aion2/bosses/mob-altknife-07.webp",
  "Executor Argo": "/images/aion2/bosses/mob-eleking-01-v02.webp",
  "Executor Kaira": "/images/aion2/bosses/mob-beritrad-01.webp",
  "Executor Tamasa": "/images/aion2/bosses/mob-radvima-01-cv02.webp",
  "Faithful Rajit": "/images/aion2/bosses/mob-dracowar-01-v03.webp",
  "Forest Warrior Aullamu": "/images/aion2/bosses/mob-owlelite-01-v01.webp",
  "Furious Saursus": "/images/aion2/bosses/mob-ursusselite-01-v01.webp",
  "Guardian Lord Nahma": "/images/aion2/bosses/mob-abboss-01.webp",
  "Harvest Manager Moshav": "/images/aion2/bosses/mob-drakanelite-03-v01.webp",
  "Heretic Layla": "/images/aion2/bosses/mob-surapriest-01-v04.webp",
  "High Commander Lagta": "/images/aion2/bosses/mob-lagta-01.webp",
  "High Overseer Nutah": "/images/aion2/bosses/mob-skurvwar-04-v03.webp",
  "Immortal Gartua": "/images/aion2/bosses/mob-gartua-01-v02.webp",
  "Kernon of the West": "/images/aion2/bosses/mob-keneir-01-v02.webp",
  "Kusan the Mad Gladiator": "/images/aion2/bosses/mob-krallelite-01-v01.webp",
  "Melted Danar": "/images/aion2/bosses/mob-dranavar-02-v01.webp",
  "Neikel of the East": "/images/aion2/bosses/mob-keneir-01-v03.webp",
  "Phantasm Kasia": "/images/aion2/bosses/mob-kasia-01.webp",
  "Predator Garsan": "/images/aion2/bosses/mob-ursusselite-01-cv01.webp",
  "Researcher Setram": "/images/aion2/bosses/mob-beritrad-03-v01.webp",
  "Ritualist Garshim": "/images/aion2/bosses/mob-krallelite-02-v01.webp",
  "Rotten Kutar": "/images/aion2/bosses/mob-bigman-01-v03.webp",
  "Scholar Aulla": "/images/aion2/bosses/mob-owlmagic-01-v01.webp",
  "Sentinel K'nash": "/images/aion2/bosses/mob-beritrad-04-v01.webp",
  "Sharp Shylak": "/images/aion2/bosses/mob-dracoelite-01-v01.webp",
  "Silent Dartan": "/images/aion2/bosses/mob-beritrad-01.webp",
  "Soul Ruler Kashapa": "/images/aion2/bosses/mob-kashapa-01.webp",
  "Special Operations Leader Linx": "/images/aion2/bosses/mob-fighterm-01-v03.webp",
  "Specter Archon Axios": "/images/aion2/bosses/mob-dstrarchone-01.webp",
  "Veteran Shujakan": "/images/aion2/bosses/mob-lycan-05.webp",
  "Visionary Karuka": "/images/aion2/bosses/mob-lycan-04.webp",
  "Watcher Kaira": "/images/aion2/bosses/mob-beritrad-01.webp",
};

// What the game's instance window shows next to an instance: players, combat power (item level before season 2) and (Conquest) the star rating.
// Compared with the game's own table of the entrances (MapEntrance, client of 2026-12-23). A missing entry simply shows nothing.
export const INSTANCE_FACTS = {
  "Krao Cave": { players: "1-5", combatPower: 0 },
  "Urugugu Canyon": { players: "2-5", combatPower: 0 },
  "Fire Temple": { players: "1-5", combatPower: 0 },
  Draupnir: { players: "1-5", combatPower: 40000 },
  "Vakron Sky Island": { players: "2-5", combatPower: 60000 },
  "Ferocious Horn Den": { players: "1-5", combatPower: 80000 },
  "Krao Cave (Conquest)": { players: "1-5", stars: 1, combatPower: 40000 },
  "Urugugu Canyon (Conquest)": { players: "2-5", stars: 2, combatPower: 60000 },
  "Fire Temple (Conquest)": { players: "1-5", stars: 3, combatPower: 80000 },
  "Draupnir (Conquest)": { players: "1-5", stars: 1, combatPower: 40000 },
  "Vakron Sky Island (Conquest)": { players: "2-5", stars: 2, combatPower: 60000 },
  "Ferocious Horn Den (Conquest)": { players: "1-5", stars: 3, combatPower: 80000 },
  "Krao Cave (Conquest, Hard)": { players: "1-5", stars: 1, combatPower: 120000 },
  "Urugugu Canyon (Conquest, Hard)": { players: "2-5", stars: 2, combatPower: 120000 },
  "Fire Temple (Conquest, Hard)": { players: "1-5", stars: 3, combatPower: 120000 },
  "Draupnir (Conquest, Hard)": { players: "1-5", stars: 1, combatPower: 120000 },
  "Abyssal Forge: Ludra": { players: "10", combatPower: 180000 },
  "Abyssal Forge: Ludra (Hard)": { players: "10", combatPower: 200000 },
  "Abyssal Forge: Ludra (Easy)": { players: "10", combatPower: 160000 },
  "Corroded Decontamination Facility": { players: "10", itemLevel: 2100 },
  "Vakron Sky Island (Conquest, Hard)": { players: "2-5", stars: 2, combatPower: 120000 },
  "Ferocious Horn Den (Conquest, Hard)": { players: "1-5", stars: 3, combatPower: 120000 },
  // Transcendence and Ascension Trial ask for more on every stage; the number here is the one of the first stage.
  "Shattered Arkanis": { players: "2-5", combatPower: 60000 }, // stage 2: 100,000
  "Deus Research Base": { players: "2-5", combatPower: 60000 }, // stage 2: 100,000
  "Submerged Life Temple": { players: "2-5", combatPower: 180000 }, // stage 2: 210,000, stage 3: 240,000
  "Tyrant's Hideout": { combatPower: 50000 }, // Normal 75,000, Hard 100,000, Challenge 150,000
  "Depository of Fates": { combatPower: 50000 }, // as Tyrant's Hideout
  "Cradle of Nihility": { players: "1-5", combatPower: 180000 },
  "Cradle of Nihility (Conquest)": { players: "2-5", combatPower: 180000 },
  "Cradle of Nihility (Conquest, Hard)": { players: "2-5", combatPower: 220000 },
  "Dying Dramata's Nest (Conquest)": { players: "2-5", combatPower: 180000 },
  "Dying Dramata's Nest (Conquest, Hard)": { players: "2-5", combatPower: 220000 },
};

// Minimum character level to enter, by English instance name - the "Entry requirements" of the game's own
// instance window (EU client list, 2026-10-02). Instances whose level is not known yet have no entry:
// no suffix and no change to their sort position, never a guessed number.
export const INSTANCE_MIN_LEVEL = {
  "Krao Cave": 20,
  "Urugugu Canyon": 28,
  "Fire Temple": 35,
  Draupnir: 45,
  "Ferocious Horn Den": 45,
  "Vakron Sky Island": 45,
  "Krao Cave (Conquest)": 45,
  "Urugugu Canyon (Conquest)": 45,
  "Fire Temple (Conquest)": 45,
  "Draupnir (Conquest)": 45,
  "Vakron Sky Island (Conquest)": 45,
  "Ferocious Horn Den (Conquest)": 45,
  "Krao Cave (Conquest, Hard)": 45,
  "Urugugu Canyon (Conquest, Hard)": 45,
  "Fire Temple (Conquest, Hard)": 45,
  "Draupnir (Conquest, Hard)": 45,
  "Abyssal Forge: Ludra": 45,
  "Abyssal Forge: Ludra (Hard)": 45,
  "Abyssal Forge: Ludra (Easy)": 45,
  "Vakron Sky Island (Conquest, Hard)": 45,
  "Ferocious Horn Den (Conquest, Hard)": 45,
  "Cradle of Nihility": 45,
  "Cradle of Nihility (Conquest)": 45,
  "Cradle of Nihility (Conquest, Hard)": 45,
  "Dying Dramata's Nest (Conquest)": 45,
  "Dying Dramata's Nest (Conquest, Hard)": 45,
  "Shattered Arkanis": 45,
  "Deus Research Base": 45,
  "Submerged Life Temple": 45,
  "Tyrant's Hideout": 45,
  "Depository of Fates": 45,
  "Root Cellar": 45,
  "Dranactus Underkeep": 45,
  "Root of the Sacred Tree": 45,
  "Crypt": 45,
  "Destruction Archon Underground Fortress": 45,
  "Blades Hideout": 45,
  "Impetusium": 45,
};

/** "Draupnir (Conquest)" -> { base: "Draupnir", stars: "★", hard: false }, "Draupnir (Conquest, Hard)" -> the same with hard: true (star rating from INSTANCE_FACTS); null for every other name. */
export function splitConquest(name) {
  const m = /^(.*) \(Conquest(, Hard)?\)$/.exec(name ?? "");
  const stars = m ? INSTANCE_FACTS[name]?.stars : undefined;
  return m && stars ? { base: m[1], stars: "★".repeat(stars), hard: m[2] !== undefined } : null;
}

// Cards and thumbnails use the 800 px copies (name-sm.webp) that sit next to the full-size instance and
// boss-banner photos; the wide heroes keep the full file. Other images have no small copy and stay as is.
const HAS_SMALL = /^\/images\/aion2\/(instances|bosses)\/(?!mob-)[^/]+\.webp$/;
export function smallPhoto(url) {
  return url && HAS_SMALL.test(url) && !url.endsWith("-sm.webp") && !url.includes("/cards/") && Object.values(INSTANCE_IMAGES).includes(url)
    ? url.replace(/\.webp$/, "-sm.webp")
    : url;
}

// Server names as the game's own text spells them in each language it ships (ServerName_<id>_desc in the
// client's L10NString, Tools/aion2-dat/build_server_names.py). Only the names that differ from the English one are listed;
// the database and the uploads always carry the English name, the site shows the reader's language.
export const SERVER_NAMES = {
  "Elyos1_FullName": {
    "ja": "天族1_長い名前",
    "ko": "천족1_긴이름"
  },
  "Elyos2_FullName": {
    "ja": "天族2_長い名前",
    "ko": "천족2_긴이름"
  },
  "Elyos3_FullName": {
    "ja": "天族3_長い名前",
    "ko": "천족3_긴이름"
  },
  "Elyos4_FullName": {
    "ja": "天族4_長い名前",
    "ko": "천족4_긴이름"
  },
  "Elyos5_FullName": {
    "ja": "天族5_長い名前",
    "ko": "천족5_긴이름"
  },
  "Asmodians1_FullName": {
    "ja": "魔族1_長い名前",
    "ko": "마족1_긴이름"
  },
  "Asmodians2_FullName": {
    "ja": "魔族2_長い名前",
    "ko": "마족2_긴이름"
  },
  "Asmodians3_FullName": {
    "ja": "魔族3_長い名前",
    "ko": "마족3_긴이름"
  },
  "Asmodians4_FullName": {
    "ja": "魔族4_長い名前",
    "ko": "마족4_긴이름"
  },
  "Asmodians5_FullName": {
    "ja": "魔族5_長い名前",
    "ko": "마족5_긴이름"
  },
  "Siel": {
    "ru": "Сиэль",
    "ja": "シエル",
    "ko": "시엘",
    "zh-TW": "希埃爾"
  },
  "Nezekan": {
    "ru": "Неджакан",
    "ja": "ネザカン",
    "ko": "네자칸",
    "zh-TW": "奈薩肯"
  },
  "Vaizel": {
    "ru": "Байзел",
    "ja": "バイゼル",
    "ko": "바이젤",
    "zh-TW": "白傑爾"
  },
  "Kaisinel": {
    "ru": "Кайсинель",
    "ja": "カイジネル",
    "ko": "카이시넬"
  },
  "Yustiel": {
    "ru": "Юстиэль",
    "ja": "ユスティエル",
    "ko": "유스티엘"
  },
  "Ariel": {
    "ru": "Ариэль",
    "ja": "アリエル",
    "ko": "아리엘",
    "zh-TW": "艾瑞爾"
  },
  "Fregion": {
    "ru": "Фрегион",
    "ja": "フレギオン",
    "ko": "프레기온"
  },
  "Meslamtaeda": {
    "ru": "Мирастад",
    "ja": "ミスランテイダ",
    "ko": "메스람타에다"
  },
  "Hithanya": {
    "ru": "Хитани",
    "ja": "ヒタニエ",
    "ko": "히타니에"
  },
  "Nania": {
    "ru": "Нания",
    "ja": "ナニア",
    "ko": "나니아"
  },
  "Tahavatha": {
    "fr": "Tahabata",
    "ru": "Тахабата",
    "ja": "タハバタ",
    "ko": "타하바타",
    "zh-TW": "塔哈巴達"
  },
  "Luteros": {
    "ru": "Лутерс",
    "ja": "ルータス",
    "ko": "루터스"
  },
  "Phernos": {
    "ru": "Фернос",
    "ja": "ペルノス",
    "ko": "페르노스"
  },
  "Daminu": {
    "ru": "Дамину",
    "ja": "ダミヌ",
    "ko": "다미누"
  },
  "Kasaka": {
    "fr": "Kasika",
    "pt": "Kassaka",
    "ru": "Касака",
    "ja": "カザク",
    "ko": "카사카",
    "zh-TW": "卡薩卡"
  },
  "Bakarma": {
    "ru": "Бакрама",
    "ja": "ヴォカルマ",
    "ko": "바카르마"
  },
  "Tsenka": {
    "de": "Hogalum",
    "ru": "Ченгарун",
    "ja": "チェンガルン",
    "ko": "챈가룽"
  },
  "Kochi": {
    "de": "Kochilum",
    "ru": "Кочирун",
    "ja": "コチルン",
    "ko": "코치룽"
  },
  "Ishtar": {
    "ru": "Иштар",
    "ja": "イシュタル",
    "ko": "이슈타르"
  },
  "Tiamat": {
    "ru": "Тиамат",
    "ja": "ティアマト",
    "ko": "티아마트"
  },
  "Poeta": {
    "fr": "Poéta",
    "ru": "Фоэта",
    "ja": "ポエタ",
    "ko": "포에타"
  },
  "Verteron": {
    "ru": "Бертрон",
    "ja": "ベルテロン",
    "ko": "베르테론"
  },
  "Nathara": {
    "ru": "Натхара",
    "ja": "ナトハラ",
    "ko": "나트하라"
  },
  "Talisra": {
    "ru": "Талира",
    "ja": "ターリスラ",
    "ko": "탈리스라"
  },
  "Zumion": {
    "ru": "Джумион",
    "ja": "ズミオン",
    "ko": "주미온"
  },
  "Nahid": {
    "ru": "Нахид",
    "ja": "ナヒード",
    "ko": "나히드"
  },
  "Asahr": {
    "ru": "Асар",
    "ja": "アサール",
    "ko": "아사르"
  },
  "Caelid": {
    "ru": "Калид",
    "ja": "カリード",
    "ko": "칼리드"
  },
  "Laveis": {
    "ru": "Ласейс",
    "ja": "ラシエス",
    "ko": "라세이스"
  },
  "Perion": {
    "ru": "Ферион",
    "ja": "フェリオン",
    "ko": "페리온"
  },
  "Dramata": {
    "de": "Dramatha",
    "ru": "Драмата",
    "ja": "ドラマタ",
    "ko": "드라마타"
  },
  "Reda": {
    "ru": "Леда",
    "ja": "レダ",
    "ko": "레다"
  },
  "Auldor": {
    "ru": "Аулдор",
    "ja": "アウルドール",
    "ko": "아울도르"
  },
  "Vakron": {
    "ru": "Вакрон",
    "ja": "バクロン",
    "ko": "바크론"
  },
  "Narun": {
    "ru": "Нарун",
    "ja": "ナルン",
    "ko": "나룬"
  },
  "Gartua": {
    "ru": "Гартуа",
    "ja": "ガルトゥア",
    "ko": "가르투아"
  },
  "Chloris": {
    "ru": "Клорис",
    "ja": "クロリス",
    "ko": "클로리스"
  },
  "Ione": {
    "ru": "Ионе",
    "ja": "イオネ",
    "ko": "이오네"
  },
  "Teina": {
    "ru": "Тейна",
    "ja": "テイナ",
    "ko": "테이나"
  },
  "Dymones": {
    "ru": "Димонес",
    "ja": "ディモネス",
    "ko": "디모네스"
  },
  "Bargott": {
    "ru": "Магот",
    "ja": "バゴット",
    "ko": "바고트"
  },
  "Atheron": {
    "fr": "Athéron",
    "ru": "Атерон",
    "ja": "アテロン",
    "ko": "아테론"
  },
  "Ruthilis": {
    "ru": "Руталис",
    "ja": "ルタリス",
    "ko": "루탈리스"
  },
  "Siliator": {
    "ru": "Силиатор",
    "ja": "シリアトール",
    "ko": "실리아토르"
  },
  "Idris": {
    "ru": "Идрис",
    "ja": "イドリス",
    "ko": "이드리스"
  },
  "Satia": {
    "ru": "Сатиа",
    "ja": "サティア",
    "ko": "사티아"
  },
  "Estian": {
    "ru": "Эстиан",
    "ja": "エスティアン",
    "ko": "에스티안"
  },
  "Rahu": {
    "ru": "Раху",
    "ja": "ラフ",
    "ko": "라후"
  },
  "Rhanman": {
    "ru": "Рануман",
    "ja": "ラヌマン",
    "ko": "라누만"
  },
  "Hebran": {
    "ru": "Хибран",
    "ja": "ヒブラン",
    "ko": "히브란"
  },
  "Urahum": {
    "ru": "Урахум",
    "ja": "ウラフム",
    "ko": "우라훔"
  },
  "Lakshmi": {
    "ru": "Лакшми",
    "ja": "ラクシュミ",
    "ko": "라크슈미"
  },
  "Thamon": {
    "ru": "Тамона",
    "ja": "タモン",
    "ko": "타몬"
  },
  "Tiere": {
    "de": "Tière",
    "ru": "Тие",
    "ja": "ティエ",
    "ko": "티에"
  },
  "Duduri": {
    "ru": "Дудури",
    "ja": "ドゥドゥリ",
    "ko": "두두리"
  },
  "Derkos": {
    "ru": "Деркос",
    "ja": "デルコス",
    "ko": "데르코스"
  },
  "Dundu": {
    "de": "Dundumom",
    "ru": "Дундунмонга",
    "ja": "スロウリー",
    "ko": "둔둔몽"
  },
  "Holyaul": {
    "de": "Sakraul",
    "ru": "Холиаула",
    "ja": "ホリーアウル",
    "ko": "홀리아울"
  },
  "Gauss": {
    "ru": "Гаус",
    "ja": "ガウス",
    "ko": "가우스"
  },
  "Lamuatan": {
    "ru": "Рамуатана",
    "ja": "ラムアタン",
    "ko": "라무아탄"
  },
  "Israphel": {
    "ru": "Израфель",
    "ja": "イズラフェル",
    "ko": "이스라펠",
    "zh-TW": "伊斯拉佩爾"
  },
  "Zikel": {
    "ru": "Джикел",
    "ja": "ジケル",
    "ko": "지켈",
    "zh-TW": "吉凱爾"
  },
  "Triniel": {
    "ru": "Триниэль",
    "ja": "トリニエル",
    "ko": "트리니엘"
  },
  "Lumiel": {
    "ru": "Румиэль",
    "ja": "ルミエル",
    "ko": "루미엘"
  },
  "Marchutan": {
    "ru": "Маркутан",
    "ja": "マルクタン",
    "ko": "마르쿠탄"
  },
  "Azphel": {
    "ru": "Асфель",
    "ja": "アスフェル",
    "ko": "아스펠",
    "zh-TW": "阿斯佩爾"
  },
  "Ereshkigal": {
    "ru": "Эрискаль",
    "ja": "エレスギガル",
    "ko": "에레슈키갈"
  },
  "Beritra": {
    "ru": "Бритра",
    "ja": "ベリトラ",
    "ko": "브리트라"
  },
  "Nemon": {
    "ru": "Немон",
    "ja": "ネモン",
    "ko": "네몬"
  },
  "Hadala": {
    "ru": "Хадала",
    "ja": "ハダル",
    "ko": "하달"
  },
  "Ludra": {
    "fr": "Eldra",
    "ru": "Рудра",
    "ja": "ルドラ",
    "ko": "루드라",
    "zh-TW": "盧德萊"
  },
  "Ulgorn": {
    "ru": "Ульгорн",
    "ja": "ウルゴルン",
    "ko": "울고른"
  },
  "Munin": {
    "ru": "Мунин",
    "ja": "ムニン",
    "ko": "무닌"
  },
  "Odar": {
    "ru": "Одар",
    "ja": "オダル",
    "ko": "오다르"
  },
  "Zemurru": {
    "de": "Zenqaka",
    "ru": "Земурру",
    "ja": "ゼンカカ",
    "ko": "젠카카"
  },
  "Kromede": {
    "ru": "Кромед",
    "ja": "クロメデ",
    "ko": "크로메데"
  },
  "Quai": {
    "fr": "Nai",
    "ru": "Квайринг",
    "ja": "クァイリン",
    "ko": "콰이링"
  },
  "Baba": {
    "de": "Babalum",
    "pt": "Vaba",
    "ru": "Бабарунг",
    "ja": "ババルン",
    "ko": "바바룽"
  },
  "Fafnir": {
    "ru": "Фафнир",
    "ja": "ファフニール",
    "ko": "파프니르"
  },
  "Indnath": {
    "ru": "Инднах",
    "ja": "インドナフ",
    "ko": "인드나흐"
  },
  "Ishalgen": {
    "ru": "Исхальген",
    "ja": "イスハルゲン",
    "ko": "이스할겐"
  },
  "Altgard": {
    "ru": "Альтгард",
    "ja": "アルトガルド",
    "ko": "알트가르드"
  },
  "Agnita": {
    "ru": "Агнита",
    "ja": "アグニター",
    "ko": "아그니타"
  },
  "Atiel": {
    "ru": "Атиэль",
    "ja": "アティエル",
    "ko": "아티엘"
  },
  "Valdemar": {
    "ru": "Вальдемар",
    "ja": "ヴァルデマール",
    "ko": "발데마르"
  },
  "Lagta": {
    "ru": "Рагт",
    "ja": "ラグタ",
    "ko": "라그타"
  },
  "Gerod": {
    "ru": "Герод",
    "ja": "ゲロード",
    "ko": "게로드"
  },
  "Urd": {
    "ru": "Урд",
    "ja": "ウルド",
    "ko": "우르드"
  },
  "Ecco": {
    "ru": "Экко",
    "ja": "エコー",
    "ko": "에코"
  },
  "Giselle": {
    "ru": "Жизель",
    "ja": "ジゼル",
    "ko": "지젤"
  },
  "Kashapa": {
    "ru": "Кашапа",
    "ja": "カシャパ",
    "ko": "카샤파"
  },
  "Stof": {
    "ru": "Стопф",
    "ja": "ストーフ",
    "ko": "스토프"
  },
  "Berk": {
    "ru": "Берк",
    "ja": "ベルク",
    "ko": "베르크"
  },
  "Nuakum": {
    "ru": "Нуакум",
    "ja": "ヌアクム",
    "ko": "누아쿰"
  },
  "Grisilla": {
    "ru": "Грисилла",
    "ja": "グリシラ",
    "ko": "그리실라"
  },
  "Santras": {
    "ru": "Сантрас",
    "ja": "サントラス",
    "ko": "산트라스"
  },
  "Reuben": {
    "ru": "Рубен",
    "ja": "ルベン",
    "ko": "루벤"
  },
  "Hugo": {
    "ru": "Хьюго",
    "ja": "ヒューゴ",
    "ko": "휴고"
  },
  "Kraki": {
    "ru": "Краки",
    "ja": "クラッキー",
    "ko": "크라키"
  },
  "Hystan": {
    "ru": "Хистан",
    "ja": "ヒスタン",
    "ko": "히스탄"
  },
  "Rathman": {
    "ru": "Ратман",
    "ja": "ラトマン",
    "ko": "라트만"
  },
  "Sigebert": {
    "ru": "Сигеберт",
    "ja": "シゲヴェルト",
    "ko": "시게베르트"
  },
  "Nazmun": {
    "ru": "Назмун",
    "ja": "ナズムン",
    "ko": "나즈문"
  },
  "Gelcos": {
    "ru": "Гелькос",
    "ja": "ガルコス",
    "ko": "겔코스"
  },
  "Paton": {
    "ru": "Патон",
    "ja": "パートン",
    "ko": "파톤"
  },
  "Pelleir": {
    "ru": "Пеллеир",
    "ja": "フェレール",
    "ko": "펠레이르"
  },
  "Elvida": {
    "ru": "Эльвида",
    "ja": "エルヴィーダ",
    "ko": "엘비다"
  },
  "Ketu": {
    "ru": "Кету",
    "ja": "ケトゥ",
    "ko": "케투"
  },
  "Pydeon": {
    "ru": "Файдион",
    "ja": "パイディオン",
    "ko": "파이디온"
  },
  "Notun": {
    "ru": "Нотун",
    "ja": "ノトゥン",
    "ko": "노툰"
  },
  "Murute": {
    "ru": "Мурт",
    "ja": "モルト",
    "ko": "무르트"
  },
  "Rotan": {
    "ru": "Рокан",
    "ja": "ロータン",
    "ko": "로탄"
  },
  "Kwapo": {
    "ru": "Кухапу",
    "ja": "クハプ",
    "ko": "쿠하푸"
  },
  "Duanka": {
    "ru": "Дванка",
    "ja": "ドゥアンカ",
    "ko": "두안카"
  },
  "Brok": {
    "ru": "Брок",
    "ja": "ブロク",
    "ko": "브로크"
  },
  "Valter": {
    "ru": "Вальтер",
    "ja": "ワルター",
    "ko": "왈터"
  },
  "Purakhi": {
    "ru": "Пурракина",
    "ja": "プラキン",
    "ko": "푸라킨"
  },
  "Ignus": {
    "ru": "Игнус",
    "ja": "イグヌス",
    "ko": "이그누스"
  },
  "Tassin": {
    "fr": "Tasin",
    "ru": "Тасин",
    "ja": "タシン",
    "ko": "타신"
  },
  "Heladrir": {
    "ru": "Хеладрир",
    "ja": "ヒルラドル",
    "ko": "힐라드르"
  }
};
