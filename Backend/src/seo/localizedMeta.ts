/** Title and description of a page for search engines, per language address (see lang.ts). Only the three main pages whose English text is written in seo/pages.ts;
 *  the guide and the article take theirs from the translations the website already has. Product terms stay as in the game ("AION 2", "DPS"). */
export interface LangText {
  title: string;
  description: string;
}

export const LOCALIZED_HOME: Record<string, LangText> = {
  de: {
    title: "Aion DPS – Daevas Power Suite | AION 2 Begleit-App & DPS-Meter",
    description: "Aion DPS, die Daevas Power Suite: kostenlose Open-Source-App für AION 2 mit Live-Kampfwerten (DPS-Meter), Overlay, Boss-Ranglisten, Charakterprofilen und Weltboss-Timern. Kein Auslesen des Spielspeichers.",
  },
  fr: {
    title: "Aion DPS – Daevas Power Suite | Application compagnon et DPS meter pour AION 2",
    description: "Aion DPS, la Daevas Power Suite : application gratuite et open source pour AION 2 avec stats de combat en direct (DPS meter), overlay, classements de boss, profils de personnages et minuteurs de boss mondiaux. Sans lecture de la mémoire du jeu.",
  },
  es: {
    title: "Aion DPS – Daevas Power Suite | App complementaria y medidor de DPS para AION 2",
    description: "Aion DPS, la Daevas Power Suite: app gratuita y de código abierto para AION 2 con estadísticas de combate en vivo (medidor de DPS), overlay, clasificaciones de jefes, perfiles de personaje y temporizadores de jefes mundiales. Sin leer la memoria del juego.",
  },
  ru: {
    title: "Aion DPS – Daevas Power Suite | Приложение-помощник и DPS-метр для AION 2",
    description: "Aion DPS (Daevas Power Suite): бесплатное приложение с открытым кодом для AION 2 с боевой статистикой в реальном времени (DPS-метр), оверлеем, рейтингами боссов, профилями персонажей и таймерами мировых боссов. Без чтения памяти игры.",
  },
  zh: {
    title: "Aion DPS – Daevas Power Suite | AION 2 辅助应用与 DPS 统计器",
    description: "Aion DPS（Daevas Power Suite）：面向 AION 2 的免费开源辅助应用，提供实时战斗数据（DPS 统计）、悬浮窗、首领排行榜、角色档案和世界首领计时器。不读取游戏内存。",
  },
  "zh-tw": {
    title: "Aion DPS – Daevas Power Suite | AION 2 輔助應用程式與 DPS 統計器",
    description: "Aion DPS（Daevas Power Suite）：適用於 AION 2 的免費開源輔助應用程式，提供即時戰鬥數據（DPS 統計）、浮動視窗、首領排行榜、角色檔案與世界首領計時器。不讀取遊戲記憶體。",
  },
  pt: {
    title: "Aion DPS – Daevas Power Suite | App complementar e medidor de DPS para AION 2",
    description: "Aion DPS, a Daevas Power Suite: app gratuito e de código aberto para AION 2 com estatísticas de combate ao vivo (medidor de DPS), overlay, rankings de chefes, perfis de personagens e timers de chefes mundiais. Sem ler a memória do jogo.",
  },
  ja: {
    title: "Aion DPS – Daevas Power Suite | AION 2 用コンパニオンアプリ & DPSメーター",
    description: "Aion DPS（Daevas Power Suite）：AION 2 向けの無料オープンソースのコンパニオンアプリ。リアルタイム戦闘統計（DPSメーター）、オーバーレイ、ボスランキング、キャラクタープロフィール、ワールドボスタイマーに対応。ゲームのメモリは読み取りません。",
  },
  ko: {
    title: "Aion DPS – Daevas Power Suite | AION 2 컴패니언 앱 & DPS 미터",
    description: "Aion DPS(Daevas Power Suite): AION 2용 무료 오픈소스 컴패니언 앱. 실시간 전투 통계(DPS 미터), 오버레이, 보스 순위, 캐릭터 프로필, 월드 보스 타이머를 제공합니다. 게임 메모리는 읽지 않습니다.",
  },
};

export const LOCALIZED_DOWNLOAD: Record<string, LangText> = {
  de: {
    title: "Aion DPS herunterladen – Kostenlose AION 2 Begleit-App & DPS-Meter für Windows",
    description: "Aion DPS, die kostenlose AION 2 Begleit-App: Live-Kampfwerte (DPS-Meter) pro Spieler, durchklickbares Overlay und optionaler Upload für Ranglisten, per passivem Paketmitschnitt. Windows-Installer mit automatischen Updates.",
  },
  fr: {
    title: "Télécharger Aion DPS – Application compagnon et DPS meter gratuit pour AION 2 (Windows)",
    description: "Aion DPS, l'application compagnon gratuite pour AION 2 : stats de combat en direct (DPS meter) par joueur, overlay transparent à travers lequel on clique et envoi facultatif vers les classements, par capture passive des paquets. Installateur Windows, mises à jour automatiques.",
  },
  es: {
    title: "Descargar Aion DPS – App complementaria y medidor de DPS gratis para AION 2 (Windows)",
    description: "Aion DPS, la app complementaria gratuita para AION 2: estadísticas de combate en vivo (medidor de DPS) por jugador, overlay transparente por el que se puede hacer clic y subida opcional a las clasificaciones, mediante captura pasiva de paquetes. Instalador para Windows con actualizaciones automáticas.",
  },
  ru: {
    title: "Скачать Aion DPS – бесплатное приложение-помощник и DPS-метр для AION 2 (Windows)",
    description: "Aion DPS – бесплатное приложение для AION 2: боевая статистика в реальном времени (DPS-метр) по каждому игроку, прозрачный оверлей, сквозь который можно кликать, и необязательная отправка в рейтинги – через пассивный захват пакетов. Установщик для Windows с автообновлением.",
  },
  zh: {
    title: "下载 Aion DPS – 免费的 AION 2 辅助应用与 DPS 统计器（Windows）",
    description: "Aion DPS，免费的 AION 2 辅助应用：按玩家显示实时战斗数据（DPS 统计）、可穿透点击的透明悬浮窗和可选的排行榜上传，通过被动抓包实现。Windows 安装程序，自动更新。",
  },
  "zh-tw": {
    title: "下載 Aion DPS – 免費的 AION 2 輔助應用程式與 DPS 統計器（Windows）",
    description: "Aion DPS，免費的 AION 2 輔助應用程式：依玩家顯示即時戰鬥數據（DPS 統計）、可穿透點擊的透明浮動視窗和可選的排行榜上傳，透過被動封包擷取實現。Windows 安裝程式，自動更新。",
  },
  pt: {
    title: "Baixar Aion DPS – App complementar e medidor de DPS grátis para AION 2 (Windows)",
    description: "Aion DPS, o app complementar gratuito para AION 2: estatísticas de combate ao vivo (medidor de DPS) por jogador, overlay transparente que deixa o clique passar e envio opcional para os rankings, por captura passiva de pacotes. Instalador para Windows com atualizações automáticas.",
  },
  ja: {
    title: "Aion DPS をダウンロード – 無料の AION 2 用コンパニオンアプリ & DPSメーター（Windows）",
    description: "Aion DPS は無料の AION 2 用コンパニオンアプリです。プレイヤーごとのリアルタイム戦闘統計（DPSメーター）、クリックが通り抜ける透過オーバーレイ、任意のランキングアップロードを、パッシブなパケットキャプチャで実現します。Windows 用インストーラー、自動更新対応。",
  },
  ko: {
    title: "Aion DPS 다운로드 – 무료 AION 2 컴패니언 앱 & DPS 미터 (Windows)",
    description: "Aion DPS는 무료 AION 2 컴패니언 앱입니다. 플레이어별 실시간 전투 통계(DPS 미터), 클릭이 통과하는 투명 오버레이, 선택형 순위 업로드를 패시브 패킷 캡처로 제공합니다. Windows 설치 프로그램, 자동 업데이트.",
  },
};

export const LOCALIZED_FEATURES: Record<string, LangText> = {
  de: {
    title: "Aion DPS Funktionen – Overlay, Pet-Karte, Zeitplan, Boss-Timer",
    description: "Alle Funktionen des kostenlosen Aion-2-DPS-Meters: Live-DPS/HPS, Overlay, Skill-Aufschlüsselung, Charakteransicht, Pet-Karte, Event-Zeitplan, Weltboss-Timer, Netzwerk-Overlay.",
  },
  fr: {
    title: "Fonctions d'Aion DPS – Overlay, carte des pets, planning, minuteurs de boss",
    description: "Toutes les fonctions du DPS meter gratuit pour Aion 2 : DPS/HPS en direct, overlay, détail des compétences, fiche de personnage, carte des pets, planning des événements, minuteurs de boss mondiaux, overlay réseau.",
  },
  es: {
    title: "Funciones de Aion DPS – Overlay, mapa de mascotas, calendario, temporizadores de jefes",
    description: "Todas las funciones del medidor de DPS gratuito para Aion 2: DPS/HPS en vivo, overlay, desglose de habilidades, vista de personaje, mapa de mascotas, calendario de eventos, temporizadores de jefes mundiales, overlay de red.",
  },
  ru: {
    title: "Возможности Aion DPS – оверлей, карта питомцев, расписание, таймеры боссов",
    description: "Все возможности бесплатного DPS-метра для Aion 2: DPS/HPS в реальном времени, оверлей, разбор умений, просмотр персонажа, карта питомцев, расписание событий, таймеры мировых боссов, сетевой оверлей.",
  },
  zh: {
    title: "Aion DPS 功能 – 悬浮窗、宠物地图、时间表、首领计时器",
    description: "免费 Aion 2 DPS 统计器的全部功能：实时 DPS/HPS、悬浮窗、技能明细、角色视图、宠物地图、活动时间表、世界首领计时器、网络悬浮窗。",
  },
  "zh-tw": {
    title: "Aion DPS 功能 – 浮動視窗、寵物地圖、時間表、首領計時器",
    description: "免費 Aion 2 DPS 統計器的全部功能：即時 DPS/HPS、浮動視窗、技能明細、角色檢視、寵物地圖、活動時間表、世界首領計時器、網路浮動視窗。",
  },
  pt: {
    title: "Recursos do Aion DPS – Overlay, mapa de pets, cronograma, timers de chefes",
    description: "Todos os recursos do medidor de DPS gratuito para Aion 2: DPS/HPS ao vivo, overlay, detalhamento de habilidades, visão do personagem, mapa de pets, cronograma de eventos, timers de chefes mundiais, overlay de rede.",
  },
  ja: {
    title: "Aion DPS の機能 – オーバーレイ、ペットマップ、タイムテーブル、ボスタイマー",
    description: "無料の Aion 2 DPSメーターのすべての機能：リアルタイムDPS/HPS、オーバーレイ、スキル内訳、キャラクタービュー、ペットマップ、イベントタイムテーブル、ワールドボスタイマー、ネットワークオーバーレイ。",
  },
  ko: {
    title: "Aion DPS 기능 – 오버레이, 펫 지도, 시간표, 보스 타이머",
    description: "무료 Aion 2 DPS 미터의 모든 기능: 실시간 DPS/HPS, 오버레이, 스킬 상세, 캐릭터 보기, 펫 지도, 이벤트 시간표, 월드 보스 타이머, 네트워크 오버레이.",
  },
};

export const LOCALIZED_ABOUT: Record<string, LangText> = {
  de: {
    title: "Über Aion DPS – Open-Source-Begleit-App für AION 2",
    description: "Was Aion DPS ist: kostenlose Open-Source-App (MIT) für AION 2 mit Website. Passiver Paketmitschnitt, kein Speicherlesen, Uploads optional, keine Konten.",
  },
  fr: {
    title: "À propos d'Aion DPS – appli open source pour AION 2",
    description: "Aion DPS : appli et site gratuits, open source (MIT), pour AION 2. Capture passive des paquets, pas de lecture mémoire, envois facultatifs, sans compte.",
  },
  es: {
    title: "Acerca de Aion DPS – App de código abierto para AION 2",
    description: "Qué es Aion DPS: app y web gratuitas de código abierto (MIT) para AION 2. Captura pasiva de paquetes, sin leer la memoria, subidas opcionales, sin cuentas.",
  },
  ru: {
    title: "Об Aion DPS – приложение с открытым кодом для AION 2",
    description: "Aion DPS: бесплатное приложение и сайт для AION 2 с открытым кодом (MIT). Пассивный перехват пакетов, без чтения памяти, выгрузка по желанию, без аккаунтов.",
  },
  zh: {
    title: "关于 Aion DPS – AION 2 开源辅助应用",
    description: "Aion DPS 是什么：面向 AION 2 的免费开源（MIT）辅助应用及网站。被动抓包，不读取游戏内存，上传完全自愿，无需账号。",
  },
  "zh-tw": {
    title: "關於 Aion DPS – AION 2 開源輔助應用程式",
    description: "Aion DPS 是什麼：針對 AION 2 的免費開源（MIT）輔助應用程式與網站。被動封包擷取，不讀取遊戲記憶體，上傳完全自願，無需帳號。",
  },
  pt: {
    title: "Sobre o Aion DPS – app de código aberto para AION 2",
    description: "O Aion DPS: app e site gratuitos de código aberto (MIT) para AION 2. Captura passiva de pacotes, sem ler a memória, envios opcionais, sem contas.",
  },
  ja: {
    title: "Aion DPS について – AION 2 用オープンソースアプリ",
    description: "Aion DPS とは：AION 2 向けの無料オープンソース（MIT）コンパニオンアプリとサイト。パッシブなパケットキャプチャで、メモリは読まず、アップロードは任意、アカウント不要。",
  },
  ko: {
    title: "Aion DPS 소개 – 아이온 2 오픈소스 보조 앱",
    description: "Aion DPS 소개: 아이온 2용 무료 오픈소스(MIT) 보조 앱과 웹사이트. 패시브 패킷 캡처, 메모리 읽기 없음, 업로드는 선택, 계정 불필요.",
  },
};

export const LOCALIZED_META: Record<string, LangText> = {
  de: {
    title: "Klassen-Meta – iDPS je Boss und Klasse, jede Woche | Aion DPS",
    description: "AION-2-Klassen-Meta: Median und Spitzenwert (oberes Zehntel) des iDPS jeder Klasse an jedem Boss, jede Woche neu aus Community-Kämpfen berechnet, immer mit der Zahl der Läufe dahinter.",
  },
  fr: {
    title: "Méta des classes – iDPS par boss et par classe, chaque semaine | Aion DPS",
    description: "Méta des classes d'AION 2 : médiane et valeur de pointe (dernier dixième) de l'iDPS de chaque classe sur chaque boss, recalculées chaque semaine à partir des combats de la communauté, toujours avec le nombre de runs.",
  },
  es: {
    title: "Meta de clases – iDPS por jefe y clase, cada semana | Aion DPS",
    description: "Meta de clases de AION 2: mediana y valor máximo (décimo superior) del iDPS de cada clase en cada jefe, recalculados cada semana con combates de la comunidad, siempre con el número de runs detrás.",
  },
  ru: {
    title: "Мета классов – iDPS по боссам и классам, каждую неделю | Aion DPS",
    description: "Мета классов AION 2: медиана и пиковое значение (верхний дециль) iDPS каждого класса на каждом боссе, пересчитываются каждую неделю по боям сообщества, всегда с числом прохождений.",
  },
  zh: {
    title: "职业环境 – 每周各首领各职业的 iDPS | Aion DPS",
    description: "AION 2 职业环境：每个职业在每个首领上的 iDPS 中位数和峰值（最高十分之一），每周根据社区战斗重新计算，并始终标明背后的次数。",
  },
  "zh-tw": {
    title: "職業環境 – 每週各首領各職業的 iDPS | Aion DPS",
    description: "AION 2 職業環境：每個職業在每個首領上的 iDPS 中位數和峰值（最高十分之一），每週根據社群戰鬥重新計算，並始終標明背後的次數。",
  },
  pt: {
    title: "Meta das classes – iDPS por chefe e classe, toda semana | Aion DPS",
    description: "Meta das classes de AION 2: mediana e valor de pico (décimo superior) do iDPS de cada classe em cada chefe, recalculados a cada semana com combates da comunidade, sempre com o número de runs por trás.",
  },
  ja: {
    title: "クラスメタ – ボス・クラス別 iDPS（毎週更新） | Aion DPS",
    description: "AION 2 のクラスメタ：各ボスでの各クラスの iDPS の中央値とピーク値（上位10分の1）を、コミュニティの戦闘から毎週再計算。常にラン数を併記します。",
  },
  ko: {
    title: "클래스 메타 – 보스·클래스별 iDPS, 매주 갱신 | Aion DPS",
    description: "AION 2 클래스 메타: 각 보스에서 각 클래스의 iDPS 중앙값과 최고치(상위 10분의 1)를 커뮤니티 전투로 매주 다시 계산하며, 항상 런 수를 함께 표시합니다.",
  },
};
