using UnityEngine;

namespace LevelsKit {
    // Есть на каждом уровне (объект «Level Setup»). Если в сцене нет персонажа (объекта с тегом Player):
    //  • playerPrefab задан — создаёт его в точке defaultSpawn;
    //  • не задан — создаёт простого тестового персонажа (капсула, WASD + мышь, E — говорить), чтобы уровень можно было пройти сразу.
    // Если персонаж переходит между сценами сам (DontDestroyOnLoad) — спаунер ничего не делает.
    [DefaultExecutionOrder(-100)]
    public class LevelsPlayerSpawner : MonoBehaviour
    {
        [Tooltip("Префаб персонажа вашей игры (с тегом Player). Пусто — тестовая капсула")]
        public GameObject playerPrefab;
        [Tooltip("Где появиться, если на уровень пришли не через вход (первый запуск сцены)")]
        public Transform defaultSpawn;

        void Awake()
        {
            if (LevelsPlayer.Find() != null)
                return;
            Vector3 position = defaultSpawn != null ? defaultSpawn.position : transform.position;
            Quaternion rotation = defaultSpawn != null ? Quaternion.Euler(0f, defaultSpawn.eulerAngles.y, 0f) : Quaternion.identity;

            if (playerPrefab != null)
            {
                GameObject player = Instantiate(playerPrefab, position, rotation);
                player.name = playerPrefab.name;
                if (!player.CompareTag("Player"))
                    LevelsPlayer.Register(player.transform);
                return;
            }
            SimplePlayerController.Create(position, rotation);
        }
    }
}
