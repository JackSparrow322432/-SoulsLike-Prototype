# Уровни «Деревня» и «Пыточная» — набор для другой игры

Два уровня с жителями, диалогами, озвучкой, репликами на ходу и переходами между ними. Персонажа, камеры, HUD и боя в наборе нет — по уровням ходит персонаж вашей игры.

## Что нужно в проекте

- Unity 6 (6000.x), URP.
- Пакеты: **Yarn Spinner 3.x** (`dev.yarnspinner.unity`) и **Input System** (`com.unity.inputsystem`). Без них скрипты набора не скомпилируются.
- Слой **Environment** (на нём стены и пол уровней). Если его нет, добавьте в Tags and Layers.

## Как подключить

1. Assets ▸ Import Package ▸ Custom Package… ▸ `Уровни - Деревня и Подземелье.unitypackage`.
2. Добавьте в File ▸ Build Profiles (Build Settings) сцены `Assets/LevelsKit/Scenes/LevelsKit_Village` и `LevelsKit_Dungeon`.
3. Откройте `LevelsKit_Village` и нажмите Play: без настройки по уровню ходит тестовая капсула (WASD, мышь, E — говорить).

## Свой персонаж

На каждой сцене есть объект **Level Setup** с компонентом `LevelsPlayerSpawner`:

- **Player Prefab** — перетащите префаб своего персонажа (с камерой). Он появится в точке Default Spawn.
- Если персонаж переходит между сценами сам (`DontDestroyOnLoad`), спаунер ничего не создаёт.

Персонаж находится по тегу **Player** (или вызовите `LevelsKit.LevelsPlayer.Register(transform)`).

Сообщения, которые получает персонаж (через `SendMessage`, реализовывать не обязательно):

| Сообщение | Когда | Что сделать |
|---|---|---|
| `OnLevelsControl(bool enabled)` | начало/конец разговора, переход между уровнями | выключить/включить управление |
| `OnLevelsTeleported()` | появился у входа после перехода | поставить камеру за спину |
| `OnLevelsTorch(GameObject torch)` | Dungeon Master дал факел | например, спрятать щит |

То же можно получить событиями `LevelsPlayer.ControlChanged` и `LevelsPlayer.Teleported`, а у `LevelsDialogue` — `onDialogueStart` / `onDialogueEnd` в инспекторе.

## Как устроено

- **Разговор**: подойти к жителю, нажать **E** (или A на геймпаде). Окно диалога по центру, ответы — мышью или стрелками.
- **Диалоги** — `Assets/_Project/Gameplay/Village/Dialogue/Village.yarn` и `.../Dungeon/Dialogue/Dungeon.yarn`. Главный герой в репликах — «Эйден»: имя можно заменить в .yarn.
- **Переходы**: в деревне на северо-западе каменный спуск → пыточная (у дубовой двери). Из пыточной назад — дубовая дверь или лестница в конце коридора (решётка открывается после разговора с Dungeon Master'ом).
  Вход — `LevelPortal` (сцена и id точки), точка появления — `LevelSpawnPoint`. Если переименуете сцены, поправьте поле Target Scene у порталов.
- **Память уровней**: переменные Yarn сохраняются при уходе со сцены и возвращаются при возвращении (до выхода из игры).
- **Пыточная**: команды Yarn `<<pull_lever>>`, `<<give_torch>>`, `<<open_way>>` — в `DungeonScene`.

Скрипты — `Assets/LevelsKit/Scripts`, пространство имён `LevelsKit`.
