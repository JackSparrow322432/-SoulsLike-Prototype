using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Yarn.Unity;

namespace LevelsKit {
    // Переходы между уровнями через входы на карте (LevelPortal → LevelSpawnPoint в другой сцене).
    // Затемнение переживает загрузку сцены; переменные Yarn каждой сцены запоминаются при уходе и
    // возвращаются при повторном входе — жители помнят разговоры, а пыточная остаётся открытой.
    // Персонаж ставится в точку появления: если он переходит между сценами сам (DontDestroyOnLoad) — переносится он,
    // иначе — тот, которого создал LevelsPlayerSpawner новой сцены.
    public static class LevelTravel
    {
        static string pendingSpawn;
        static bool busy;
        static readonly Dictionary<string, (Dictionary<string, float>, Dictionary<string, string>, Dictionary<string, bool>)> savedVariables =
            new Dictionary<string, (Dictionary<string, float>, Dictionary<string, string>, Dictionary<string, bool>)>();

        public static bool Busy => busy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            pendingSpawn = null;
            busy = false;
            savedVariables.Clear();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        public static void Go(string scene, string spawnId)
        {
            if (busy || string.IsNullOrEmpty(scene))
                return;
            busy = true;
            LevelFader.Instance.StartCoroutine(Travel(scene, spawnId));
        }

        static IEnumerator Travel(string scene, string spawnId)
        {
            LevelsPlayer.SetControl(false);
            yield return LevelFader.Instance.Fade(1f, 0.9f);
            SaveVariables(SceneManager.GetActiveScene().name);
            pendingSpawn = spawnId;
            AsyncOperation load = SceneManager.LoadSceneAsync(scene);
            while (load != null && !load.isDone)
                yield return null;
            yield return null;
            LevelsPlayer.SetControl(true);
            yield return LevelFader.Instance.Fade(0f, 0.9f);
            busy = false;
        }

        static void SaveVariables(string sceneName)
        {
            DialogueRunner runner = Object.FindFirstObjectByType<DialogueRunner>();
            if (runner == null)
                return;
            var (floats, strings, bools) = runner.VariableStorage.GetAllVariables();
            savedVariables[sceneName] = (new Dictionary<string, float>(floats), new Dictionary<string, string>(strings), new Dictionary<string, bool>(bools));
        }

        // После Awake объектов новой сцены (и спаунера персонажа), но до их Start
        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (savedVariables.TryGetValue(scene.name, out var vars))
                foreach (DialogueRunner runner in Object.FindObjectsByType<DialogueRunner>(FindObjectsSortMode.None))
                    runner.VariableStorage.SetAllVariables(
                        new Dictionary<string, float>(vars.Item1), new Dictionary<string, string>(vars.Item2), new Dictionary<string, bool>(vars.Item3));

            if (string.IsNullOrEmpty(pendingSpawn))
                return;
            string id = pendingSpawn;
            pendingSpawn = null;
            foreach (LevelSpawnPoint spawn in Object.FindObjectsByType<LevelSpawnPoint>(FindObjectsSortMode.None))
            {
                if (spawn.id != id)
                    continue;
                LevelsPlayer.Teleport(spawn.transform.position, Quaternion.Euler(0f, spawn.transform.eulerAngles.y, 0f));
                return;
            }
            Debug.LogWarning($"[LevelsKit] В сцене {scene.name} нет точки появления «{id}»");
        }
    }
}
