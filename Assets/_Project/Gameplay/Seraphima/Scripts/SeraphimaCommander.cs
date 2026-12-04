using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace SG {
    // Серафима: приказы Эйдена. Доступны, только когда её отношение достигло порога (50).
    // Зажать Q — прицел (точка в центре экрана и метка в мире);
    // навести на врага и нажать E — атаковать его; навести на землю и нажать E — идти в эту точку.
    // Пока Q зажата, E не срабатывает как «Взаимодействие».
    [DefaultExecutionOrder(-100)] // раньше PlayerManager, чтобы успеть погасить a_Input
    public class SeraphimaCommander : MonoBehaviour
    {
        [SerializeField] SeraphimaBrain seraphima;
        [SerializeField] SeraphimaRelationship relationship;
        [SerializeField] Camera cam;
        [SerializeField] float maxDistance = 60f;
        [SerializeField] Key aimKey = Key.Q;
        [SerializeField] Key orderKey = Key.E;

        [Header("Метка прицела")]
        [SerializeField] Color groundColor = new Color(1f, 0.95f, 0.7f);
        [SerializeField] Color enemyColor = new Color(1f, 0.3f, 0.2f);

        InputHandler inputHandler;
        CharacterStatsManager ownStats;
        GameObject marker;
        Material markerMaterial;
        bool aimingEnemy;

        public bool Unlocked => relationship == null || relationship.CanCommand;
        public bool Aiming { get; private set; }

        void Awake()
        {
            inputHandler = GetComponent<InputHandler>();
            ownStats = GetComponent<CharacterStatsManager>();

            marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "Seraphima Command Marker";
            Destroy(marker.GetComponent<Collider>());
            marker.transform.localScale = Vector3.one * 0.5f;
            markerMaterial = marker.GetComponent<Renderer>().material;
            marker.SetActive(false);
        }

        void OnDestroy()
        {
            if (marker != null)
                Destroy(marker);
        }

        void Update()
        {
            if (cam == null)
                cam = Camera.main;

            Keyboard kb = Keyboard.current;
            Aiming = Unlocked && seraphima != null && cam != null && kb != null && kb[aimKey].isPressed
                     && (ownStats == null || !ownStats.isDead);

            if (!Aiming)
            {
                marker.SetActive(false);
                return;
            }

            // E во время прицела — приказ, а не «Взаимодействие»
            if (inputHandler != null)
                inputHandler.a_Input = false;

            if (!TryAim(out Vector3 point, out EnemyManager enemy))
            {
                marker.SetActive(false);
                return;
            }

            aimingEnemy = enemy != null;
            marker.SetActive(true);
            marker.transform.position = enemy != null ? enemy.transform.position + Vector3.up * 2.3f : point + Vector3.up * 0.1f;
            markerMaterial.color = enemy != null ? enemyColor : groundColor;

            if (kb[orderKey].wasPressedThisFrame)
            {
                if (enemy != null) seraphima.CommandAttack(enemy);
                else seraphima.CommandMove(point);
            }
        }

        // Луч из центра экрана: камера от третьего лица, курсор спрятан
        bool TryAim(out Vector3 point, out EnemyManager enemy)
        {
            point = default;
            enemy = null;

            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] rayHits = Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(rayHits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit h in rayHits)
            {
                // Пропускаем самого Эйдена и Серафиму
                if (h.transform.IsChildOf(transform) || h.transform.IsChildOf(seraphima.transform))
                    continue;

                EnemyManager hitEnemy = h.collider.GetComponentInParent<EnemyManager>();
                if (hitEnemy != null)
                {
                    CharacterStatsManager stats = hitEnemy.characterStatsManager;
                    bool hostile = stats != null && !stats.isDead && (ownStats == null || stats.teamIDNumber != ownStats.teamIDNumber);
                    if (hostile)
                    {
                        enemy = hitEnemy;
                        point = hitEnemy.transform.position;
                        return true;
                    }
                    continue; // союзник или труп — смотрим дальше
                }

                if (NavMesh.SamplePosition(h.point, out NavMeshHit nav, 2f, NavMesh.AllAreas))
                {
                    point = nav.position;
                    return true;
                }
                return false;
            }
            return false;
        }

        // Прицел в центре экрана
        void OnGUI()
        {
            if (!Aiming)
                return;

            const float size = 6f;
            Color old = GUI.color;
            GUI.color = aimingEnemy ? enemyColor : groundColor;
            GUI.DrawTexture(new Rect(Screen.width / 2f - size / 2f, Screen.height / 2f - size / 2f, size, size), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
