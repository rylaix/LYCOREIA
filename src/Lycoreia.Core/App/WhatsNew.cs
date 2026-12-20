// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using System.Collections.Generic;

namespace Lycoreia
{
    public static class WhatsNew
    {
        public sealed class Item
        {
            public readonly string Title, Text, TryIt;
            public Item(string title, string text, string tryIt) { Title = title; Text = text; TryIt = tryIt ?? ""; }
        }
        public sealed class Section { public string Title, Tab; public List<Item> Items = new List<Item>(); }

        public static readonly List<Section> Sections = new List<Section>
        {
            new Section { Title = "New: how friends move", Tab = "Players", Items =
            {
                new Item("Turning like a person", "When a friend looks around, the head turns first, then the chest, and the feet only step on a big turn. While they stand still, their feet stay planted.", "Stand still and spin the camera while a friend watches you."),
                new Item("Two-handed vacpack", "Your friend holds the vacpack with both hands and points it where they aim. The suction stream comes straight out of the nozzle.", "Look up and down while you vacuum."),
                new Item("A working vacpack", "Switching slots slides the front handle back, as in first person. The coil and the nozzle spin when vacuuming or shooting, and the coil changes colour.", "Switch slots and shoot while a friend watches."),
                new Item("Shots with weight", "Every shot kicks the vacpack back into the shoulder. The Pulse Wave and the jetpack move the body too.", "Shoot a few plorts in a row next to a friend."),
                new Item("Controller in menus", "The Lycoreia menus work with a controller, and text fields open an on-screen keyboard. F8 opens the Multiplayer menu.", "Press View/Select on the main menu."),
            } },
            new Section { Title = "New: one world for everyone", Tab = "World", Items =
            {
                new Item("Slimes act together", "Every slime and chicken does the same thing on every screen: hops, naps, rolls, roars and explosions happen at the same moment for everyone.", "Stand next to a friend near Boom Slimes or Saber Slimes and watch the same slime."),
                new Item("Feel the blast", "A Boom Slime's explosion, a Feral Slime Stomp or an Angler Slime's daze hits every player nearby, not only the one whose game runs the slime.", "As the joining player, walk up to a Boom Slime far away from the host."),
                new Item("Storms for two", "In a Thunderstorm, lightning strikes and tornadoes hit the same spot for everyone, and lightning drops land once.", "Wait out a Thunderstorm together."),
                new Item("Radiant Slimes", "Radiant Slimes caught by any player count for the shared ranch and stay in the host's save.", ""),
                new Item("Host's world settings", "Tarr, Feral Aggression and damage come from the host's world while you play together. Your own settings come back when you leave.", "Join a world that has Tarr turned off."),
                new Item("The Caretaker", "The Caretaker waits in the same spot for every player.", ""),
            } },
            new Section { Title = "New: gadgets and ranch", Tab = "Ranch", Items =
            {
                new Item("Shared gadget storage", "Items in Warp Depots, Linked Cannons, Stunt Cannons and Display Cases are the same for every player and stay in the host's save.", "Put a plort into a Warp Depot and let your friend take it out of the linked one."),
                new Item("Decorizer", "Whatever anyone stores in the Decorizer, and its settings, is shared.", "As the joining player, put decorations into the Decorizer."),
                new Item("Snares and Echo Nets", "Bait, snared Gordos and Echo Net drops are the same for everyone, and each drop comes once.", "Bait a Gordo Snare and check it from the other game."),
                new Item("7Zee Rewards Club", "Plorts anyone deposits fill the same reward bars, and each reward is handed out once.", "Deposit plorts for 7Zee rewards together."),
                new Item("Colours and styles", "Ranch colours picked by anyone and Secret Styles anyone finds are shared.", "Change the ranch colours in the Ranch House."),
                new Item("No more doubles", "Chicken Cloners, Phase Lemons, Puddle and Fire Slimes, pollen and vine bulbs no longer make extra copies on the other player's game.", "Drop a chicken into a Chicken Cloner while a friend watches."),
            } },
            new Section { Title = "Fixed", Tab = "Fixed", Items =
            {
                new Item("Ember Valley trips", "A joining player coming back from Ember Valley no longer lands on an error screen.", ""),
                new Item("Tarr", "Tarr that fall into water or the sea die for every player, and the Grey Labyrinth Tarr grows the same for everyone.", ""),
                new Item("Upgrade components", "Components looted by any player go to the shared ranch. Components missing from older saves are given back.", "Open a Treasure Pod with a component as the joining player."),
                new Item("Gordos", "Gordos fed by a joining player burst even when the host is far away, pay their reward once and show on every map.", ""),
                new Item("Doors and skins", "Doors and gates the host opened are open for a late joiner, and the host's vac and ranch skins work for them.", ""),
                new Item("Vacuuming", "Picking up items a friend just shot out no longer lags, and plorts and fruit no longer vanish for a joining player.", ""),
                new Item("Crates and fruit", "A joining player no longer spawns extra crates and fruit on every zone visit.", ""),
            } },
        };

        public static readonly List<Section> SectionsRu = new List<Section>
        {
            new Section { Title = "Новое: как двигаются друзья", Tab = "Игроки", Items =
            {
                new Item("Живые повороты", "Когда друг оглядывается, сначала поворачивается голова, потом грудь, а ноги переступают только при большом повороте. Пока друг стоит, ноги не скользят.", "Стой на месте и покрути камеру, пока друг смотрит на тебя."),
                new Item("Вакпак в двух руках", "Друг держит вакпак обеими руками и направляет его туда, куда смотрит. Поток всасывания идёт прямо из сопла.", "Посмотри вверх и вниз, пока всасываешь."),
                new Item("Вакпак в деле", "При смене отсека передняя рукоять отъезжает назад, как от первого лица. Спираль и сопло крутятся при всасывании и выстреле, а спираль меняет цвет.", "Переключи отсек и выстрели, пока друг смотрит."),
                new Item("Отдача", "Каждый выстрел толкает вакпак назад, в плечо. Импульсная волна и реактивный ранец тоже двигают тело.", "Выстрели несколько плортов подряд рядом с другом."),
                new Item("Геймпад в меню", "Меню Lycoreia работают с геймпадом, а поля ввода открывают экранную клавиатуру. F8 открывает меню Multiplayer.", "Нажми View/Select в главном меню."),
            } },
            new Section { Title = "Новое: один мир на всех", Tab = "Мир", Items =
            {
                new Item("Слаймы заодно", "Каждый слайм и каждая курица ведут себя одинаково на всех экранах: прыжки, сон, катание, рык и взрывы происходят у всех в один момент.", "Встань рядом с другом возле бум-слаймов или саблезубых слаймов и смотрите на одного и того же слайма."),
                new Item("Взрывная волна", "Взрыв бум-слайма, стук дикого слайма или оглушение удильщика-слайма задевают всех игроков рядом, а не только того, чья игра управляет слаймом.", "Присоединившись к другу, подойди к бум-слайму подальше от хоста."),
                new Item("Гроза на двоих", "Во время грозы молнии и торнадо бьют в одно и то же место у всех, а то, что остаётся после молнии, выпадает один раз.", "Переждите грозу вместе."),
                new Item("Лучистые слаймы", "Лучистые слаймы, пойманные любым игроком, засчитываются общему ранчо и остаются в сохранении хоста.", ""),
                new Item("Настройки мира хоста", "Пока вы играете вместе, варры, уровень агрессии диких слаймов и урон берутся из мира хоста. Твои настройки вернутся, когда выйдешь.", "Подключись к миру, где варры выключены."),
                new Item("Хранитель", "Хранитель ждёт в одном и том же месте у всех игроков.", ""),
            } },
            new Section { Title = "Новое: устройства и ранчо", Tab = "Ранчо", Items =
            {
                new Item("Общие хранилища", "Предметы в варп-хранилищах, сопряжённых пушках, пушках для трюков и стеклянных шкафах одинаковы у всех и остаются в сохранении хоста.", "Положи плорт в варп-хранилище, а друг пусть заберёт его из сопряжённого."),
                new Item("Декоратор", "Всё, что кто-то кладёт в декоратор, и его настройки теперь общие.", "Присоединившись к другу, положи украшения в декоратор."),
                new Item("Ловушки и эхоловы", "Приманка, пойманные гордо и добыча из эхоловов одинаковы у всех, и каждая добыча выпадает один раз.", "Положи приманку в ловушку на гордо и проверь её из игры друга."),
                new Item("Премиальный клуб 7Zee", "Плорты, которые сдаёт любой игрок, заполняют одни и те же шкалы наград, а каждая награда выдаётся один раз.", "Сдавайте плорты за награды клуба 7Zee вместе."),
                new Item("Цвета и тайные стили", "Цвета ранчо, выбранные кем угодно, и найденные тайные стили теперь общие.", "Поменяй цвета ранчо в доме на ранчо."),
                new Item("Больше никаких копий", "Клонирователи куриц, фазовые лимоны, лужицы-слаймы и огненные слаймы, пыльца и почки лозы больше не создают лишние копии в игре другого игрока.", "Брось курицу в клонирователь куриц, пока друг смотрит."),
            } },
            new Section { Title = "Исправлено", Tab = "Исправлено", Items =
            {
                new Item("Поездки в Тлеющую долину", "Присоединившийся игрок, возвращаясь из Тлеющей долины, больше не попадает на экран ошибки.", ""),
                new Item("Варры", "Варры, упавшие в воду или в море, погибают у всех, а варр в Сером лабиринте растёт у всех одинаково.", ""),
                new Item("Компоненты улучшений", "Компоненты, найденные любым игроком, идут на общее ранчо. Компоненты, потерянные в старых сохранениях, возвращаются.", "Присоединившись к другу, открой сокровищницу с компонентом."),
                new Item("Гордо", "Гордо, которых кормит присоединившийся игрок, лопаются, даже если хост далеко, выдают награду один раз и видны на всех картах.", ""),
                new Item("Двери и стили", "Двери и ворота, которые открыл хост, открыты и для тех, кто подключился позже, а стили вакпака и ранчо хоста доступны им тоже.", ""),
                new Item("Всасывание", "Подбирать предметы, которые друг только что выстрелил, теперь можно без задержки, а плорты и фрукты больше не пропадают у присоединившегося игрока.", ""),
                new Item("Ящики и фрукты", "Присоединившийся игрок больше не создаёт лишние ящики и фрукты при каждом входе в зону.", ""),
            } },
        };

        public static readonly List<Section> SectionsEs = new List<Section>
        {
            new Section { Title = "Novedad: cómo se mueven tus amigos", Tab = "Jugadores", Items =
            {
                new Item("Giros naturales", "Cuando un amigo mira a su alrededor, primero gira la cabeza, luego el pecho, y los pies solo dan un paso en un giro grande. Mientras está quieto, los pies no se deslizan.", "Quédate quieto y gira la cámara mientras tu amigo te mira."),
                new Item("Vacpack a dos manos", "Tu amigo sujeta el vacpack con las dos manos y apunta adonde mira. El chorro de aspiración sale recto de la boquilla.", "Mira arriba y abajo mientras aspiras."),
                new Item("Un vacpack que funciona", "Al cambiar de ranura, el asa delantera se desliza hacia atrás, como en primera persona. La espiral y la boquilla giran al aspirar y al disparar, y la espiral cambia de color.", "Cambia de ranura y dispara mientras tu amigo mira."),
                new Item("Retroceso", "Cada disparo empuja el vacpack hacia el hombro. La Onda de Pulso y el jetpack también mueven el cuerpo.", "Dispara varios plorts seguidos junto a un amigo."),
                new Item("Mando en los menús", "Los menús de Lycoreia funcionan con mando, y los campos de texto abren un teclado en pantalla. F8 abre el menú Multiplayer.", "Pulsa View/Select en el menú principal."),
            } },
            new Section { Title = "Novedad: un mismo mundo para todos", Tab = "Mundo", Items =
            {
                new Item("Slimes sincronizados", "Cada slime y cada gallina hace lo mismo en todas las pantallas: saltos, siestas, giros, rugidos y explosiones ocurren a la vez para todos.", "Ponte junto a un amigo cerca de Slimes Búm o Slimes Sable y mirad el mismo slime."),
                new Item("Siente la explosión", "La explosión de un Slime Búm, el Pisotón de Slime Salvaje o el aturdimiento de un Slime Pescador alcanzan a todos los jugadores cercanos, no solo a quien controla el slime.", "Al unirte a un amigo, acércate a un Slime Búm lejos del anfitrión."),
                new Item("Tormentas para dos", "En una Tormenta eléctrica, los rayos y los tornados caen en el mismo sitio para todos, y lo que deja el rayo cae una sola vez.", "Esperad juntos a que pase una Tormenta eléctrica."),
                new Item("Slimes radiantes", "Los Slimes radiantes que atrapa cualquier jugador cuentan para el rancho compartido y se quedan en la partida del anfitrión.", ""),
                new Item("Ajustes del anfitrión", "Mientras jugáis juntos, el Alquitrrán, la Agresión salvaje y el daño vienen del mundo del anfitrión. Tus ajustes vuelven cuando sales.", "Únete a un mundo con el Alquitrrán desactivado."),
                new Item("El Cuidador", "El Cuidador espera en el mismo sitio para todos los jugadores.", ""),
            } },
            new Section { Title = "Novedad: artefactos y rancho", Tab = "Rancho", Items =
            {
                new Item("Almacenes compartidos", "Lo que hay en los Depósitos Cronotemporales, Cañones de enlace, Cañones de acrobacias y Expositores es igual para todos y se guarda en la partida del anfitrión.", "Mete un plort en un Depósito Cronotemporal y que tu amigo lo saque del enlazado."),
                new Item("Decorizador", "Lo que cualquiera guarda en el Decorizador, y sus ajustes, se comparte.", "Al unirte a un amigo, mete decoraciones en el Decorizador."),
                new Item("Cepos y Redes Eco", "El cebo, los Gordos atrapados y lo que dan las Redes Eco es igual para todos, y cada objeto aparece una sola vez.", "Pon cebo en un Cepo de Gordo y compruébalo desde el otro juego."),
                new Item("Recompensas del Club 7Zee", "Los plorts que entrega cualquiera llenan las mismas barras de recompensa, y cada recompensa se entrega una sola vez.", "Entregad plorts juntos para las recompensas del Club 7Zee."),
                new Item("Colores y estilos", "Los colores del rancho que elige cualquiera y los Estilos Secretos que encuentra se comparten.", "Cambia los colores del rancho en la Casa Rancho."),
                new Item("Se acabaron las copias", "Los Clonadores de Pollos, los Limones Fase, los Slimes Charco y Fuego, el polen y los capullos de enredadera ya no crean copias de más en el juego del otro jugador.", "Echa un pollo en un Clonador de Pollos mientras tu amigo mira."),
            } },
            new Section { Title = "Correcciones", Tab = "Correcciones", Items =
            {
                new Item("Valle de Brasas", "Un jugador unido que vuelve del Valle de Brasas ya no acaba en una pantalla de error.", ""),
                new Item("Alquitrrán", "El Alquitrrán que cae al agua o al mar muere para todos, y el Alquitrrán del Laberinto Gris crece igual para todos.", ""),
                new Item("Componentes de mejora", "Los componentes que consigue cualquier jugador van al rancho compartido. Los que faltaban en partidas antiguas se devuelven.", "Al unirte a un amigo, abre una Vaina de Tesoro con un componente."),
                new Item("Gordos", "Los Gordos que alimenta un jugador unido explotan aunque el anfitrión esté lejos, dan su recompensa una vez y salen en todos los mapas.", ""),
                new Item("Puertas y estilos", "Las puertas y verjas que abrió el anfitrión están abiertas para quien se une más tarde, y los estilos de vacpack y de rancho del anfitrión también le sirven.", ""),
                new Item("Aspirar", "Recoger lo que un amigo acaba de disparar ya no va con retraso, y los plorts y la fruta ya no desaparecen para un jugador unido.", ""),
                new Item("Cajas y fruta", "Un jugador unido ya no crea cajas y fruta de más cada vez que entra en una zona.", ""),
            } },
        };

        public static List<Section> For(string lang) => lang == "ru" ? SectionsRu : lang == "es" ? SectionsEs : Sections;
    }
}
