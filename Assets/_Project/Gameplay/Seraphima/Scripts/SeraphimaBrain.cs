using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace SG {
    public enum SeraphimaAction { None, LightAttack, Shield, Heal, Distract }
    public enum SeraphimaOrder { None, Attack, MoveTo }

    // Серафима: «мозг» поверх компаньона проекта.
    // Движение, анимации и погоня остаются на состояниях компаньона (CompanionState*),
    // а решения в бою принимает utility-ИИ: каждые 0.25 с оценивает 4 действия и выбирает лучшее.
    // Учитывает стиль игрока (PlayerStyleTracker), энергию и отношение к Эйдену.
    // Лечит только при отношении >= 20; приказы Эйдена (Q + E) выполняет только при отношении >= 50.
    // Ниже -30 не помогает совсем; при -100 улетает далеко от Эйдена и ждёт там, пока отношение не вырастет.
    [RequireComponent(typeof(EnemyManager))]
    public class SeraphimaBrain : MonoBehaviour
    {
        [Header("Ссылки")]
        [SerializeField] PlayerStyleTracker style;
        [SerializeField] SeraphimaVoice voice;
        [SerializeField] SeraphimaRelationship relationship;
        [SerializeField] SeraphimaMoveToPointState moveToPointState;
        [SerializeField] State idleState;

        [Header("Заклинания (ассеты проекта)")]
        [SerializeField] ProjectileSpell attackSpell;
        [SerializeField] HealingSpell healSpell;

        [Header("Бой")]
        [SerializeField] LayerMask characterMask = ~0;
        [SerializeField] float senseRadius = 15f;
        [SerializeField] float attackRange = 12f;
        [Tooltip("Насколько щит уменьшает урон по Эйдену, %")]
        [SerializeField] float shieldAbsorption = 70f;
        [SerializeField] float shieldSeconds = 3f;
        [SerializeField] float stunSeconds = 2.5f;
        [SerializeField] float thinkInterval = 0.25f;

        [Header("Приказы Эйдена")]
        [Tooltip("Сколько секунд она стоит в указанной точке, потом возвращается к Эйдену")]
        [SerializeField] float holdPointSeconds = 8f;
        [Tooltip("Через сколько секунд приказ атаковать сбрасывается, если враг ещё жив")]
        [SerializeField] float attackOrderSeconds = 20f;
        [Tooltip("Поводок (как далеко от Эйдена можно уйти), пока выполняется приказ")]
        [SerializeField] float orderLeash = 40f;

        [Header("Уход при отношении -100")]
        [Tooltip("Как далеко от Эйдена она улетает")]
        [SerializeField] float leaveDistance = 35f;
        [SerializeField] float leaveFlightSeconds = 2.5f;
        [SerializeField] float leaveFlightHeight = 6f;
        [SerializeField] Color leaveColor = new Color(0.55f, 0.1f, 0.9f);

        [Header("Стоимость энергии")]
        [SerializeField] float costLight = 15f, costShield = 30f, costHeal = 40f, costDistract = 20f;

        [Header("Перезарядка, с")]
        [SerializeField] float cdLight = 1.5f, cdShield = 8f, cdHeal = 12f, cdDistract = 10f;

        [Header("Свет эффектов")]
        [SerializeField] Color shieldColor = new Color(0.4f, 0.7f, 1f);
        [SerializeField] Color distractColor = new Color(1f, 0.85f, 0.3f);
        [SerializeField] Color stunColor = new Color(0.7f, 0.4f, 1f);

        EnemyManager self;
        EnemyStatsManager selfStats;
        EnemyAnimatorManager animatorManager;
        CompanionSpellCaster caster;
        SeraphimaEnergy energy;

        float nextThink, stunnedUntil;
        float readyLight, readyShield, readyHeal, readyDistract;
        float baseLeash, baseReturn;
        int lastHealth;
        readonly Collider[] hits = new Collider[32];

        CharacterStatsManager orderTarget;
        float orderUntil;

        public bool IsStunned => Time.time < stunnedUntil;
        public SeraphimaAction LastAction { get; private set; }
        public SeraphimaOrder CurrentOrder { get; private set; }

        public bool CanHeal => relationship == null || relationship.CanHeal;
        public bool CanCommand => relationship == null || relationship.CanCommand;
        public bool CanHelp => relationship == null || relationship.CanHelp;
        // Улетела (или летит) от Эйдена
        public bool IsAway { get; private set; }
        public bool IsFlying { get; private set; }

        CharacterManager Host => self.companion;
        CharacterStatsManager HostStats => Host != null ? Host.characterStatsManager : null;

        void Awake()
        {
            self = GetComponent<EnemyManager>();
            selfStats = GetComponent<EnemyStatsManager>();
            animatorManager = GetComponentInChildren<EnemyAnimatorManager>();
            caster = GetComponent<CompanionSpellCaster>();
            energy = GetComponent<SeraphimaEnergy>();

            baseLeash = self.maxDistanceFromCompanion;
            baseReturn = self.returnDistanceFromCompanion;

            // Серафима не умирает: удар, который убил бы, только оглушает
            if (selfStats != null)
                selfStats.deathGuard = PreventDeath;
        }

        void Start()
        {
            lastHealth = selfStats != null ? selfStats.currentHealth : 0;
        }

        void Update()
        {
            if (selfStats == null || Host == null)
                return;

            // Любой удар по ней — оглушение, здоровье сразу возвращается
            if (selfStats.currentHealth < lastHealth)
            {
                selfStats.currentHealth = selfStats.maxHealth;
                if (selfStats.enemyHealthBar != null)
                    selfStats.enemyHealthBar.SetHealth(selfStats.currentHealth);
                if (!IsStunned)
                    Stun(stunSeconds);
            }
            lastHealth = selfStats.currentHealth;

            UpdateAbandon();
            if (IsAway)
                return; // далеко и обижена: ничего не делает

            UpdateOrder();
            UpdateLeash();

            // Ниже -30 она в бой за Эйдена не вступает: просто идёт следом
            if (!CanHelp && CurrentOrder == SeraphimaOrder.None && self.currentTarget != null)
                self.currentTarget = null;

            if (IsStunned || self.isInteracting || Time.time < nextThink)
                return;

            nextThink = Time.time + thinkInterval;
            Think();
        }

        // ---------- Приказы ----------

        // Приказ атаковать конкретного врага
        public bool CommandAttack(EnemyManager enemy)
        {
            if (!CanCommand || enemy == null || enemy == self || enemy.characterStatsManager.isDead)
                return false;

            if (CurrentOrder == SeraphimaOrder.MoveTo)
                LeaveMoveState();

            CurrentOrder = SeraphimaOrder.Attack;
            orderTarget = enemy.characterStatsManager;
            orderUntil = Time.time + attackOrderSeconds;
            self.currentTarget = orderTarget;
            if (voice != null)
                voice.BarkNode("Seraphima_OrderAttack", true);
            return true;
        }

        // Приказ идти в точку
        public bool CommandMove(Vector3 point)
        {
            if (!CanCommand || moveToPointState == null)
                return false;

            CurrentOrder = SeraphimaOrder.MoveTo;
            orderTarget = null;
            orderUntil = float.MaxValue; // заканчивает само состояние, когда отстоит holdPointSeconds
            self.currentTarget = null;
            moveToPointState.Begin(point, holdPointSeconds, this);
            self.currentState = moveToPointState;
            if (voice != null)
                voice.BarkNode("Seraphima_OrderMove", true);
            return true;
        }

        public void CancelOrder()
        {
            if (CurrentOrder == SeraphimaOrder.MoveTo)
                LeaveMoveState();
            if (CurrentOrder == SeraphimaOrder.Attack && self.currentTarget == orderTarget)
                self.currentTarget = null;

            CurrentOrder = SeraphimaOrder.None;
            orderTarget = null;
        }

        // Вызывает SeraphimaMoveToPointState, когда она отстояла своё в точке
        public void OnMoveOrderFinished()
        {
            CurrentOrder = SeraphimaOrder.None;
        }

        void LeaveMoveState()
        {
            if (self.currentState == moveToPointState && idleState != null)
                self.currentState = idleState;
        }

        void UpdateOrder()
        {
            if (CurrentOrder == SeraphimaOrder.None)
                return;

            if (!CanCommand || Time.time > orderUntil)
            {
                CancelOrder();
                return;
            }

            if (CurrentOrder == SeraphimaOrder.Attack)
            {
                // Враг погиб — приказ выполнен
                if (orderTarget == null || orderTarget.isDead)
                {
                    CancelOrder();
                    return;
                }
                // Состояния могли выбрать другую цель — возвращаем указанную
                self.currentTarget = orderTarget;
            }
        }

        // Чем хуже отношение, тем дальше она держится от Эйдена; на приказе — длинный поводок
        void UpdateLeash()
        {
            float extra = 0f;
            if (relationship != null)
            {
                if (relationship.Tier == RelationshipTier.Hostile) extra = 3f;
                else if (relationship.Tier == RelationshipTier.Wary) extra = 1f;
            }

            self.returnDistanceFromCompanion = baseReturn + extra;
            self.maxDistanceFromCompanion = CurrentOrder != SeraphimaOrder.None ? orderLeash : baseLeash + extra;
        }

        // ---------- Уход при отношении -100 ----------

        void UpdateAbandon()
        {
            bool abandoned = relationship != null && relationship.Abandoned;
            if (abandoned && !IsAway)
                StartCoroutine(FlyAway());
            else if (!abandoned && IsAway && !IsFlying)
                ComeBack();
        }

        IEnumerator FlyAway()
        {
            IsAway = true;
            IsFlying = true;
            CancelOrder();
            self.currentTarget = null;
            LastAction = SeraphimaAction.None;
            // Поводок не тянет её обратно
            self.maxDistanceFromCompanion = float.MaxValue;
            if (voice != null)
                voice.BarkNode("Seraphima_Leave", true);

            Vector3 start = transform.position;
            Vector3 landing = FindLeavePoint(start);
            FaceTo(landing);

            // В полёте состояния компаньона не работают (иначе она «бежала» бы по воздуху)
            self.currentState = null;

            CharacterController controller = GetComponent<CharacterController>();
            if (controller != null)
                controller.enabled = false;
            if (animatorManager != null)
            {
                animatorManager.anim.SetFloat("Vertical", 0f);
                animatorManager.anim.SetFloat("Horizontal", 0f);
            }

            Light glow = CreateLight(transform, leaveColor, 6f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.1f, leaveFlightSeconds))
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                transform.position = Vector3.Lerp(start, landing, e) + Vector3.up * Mathf.Sin(Mathf.PI * t) * leaveFlightHeight;
                yield return null;
            }
            transform.position = landing;
            if (glow != null)
                Destroy(glow.gameObject);

            if (controller != null)
                controller.enabled = true;

            Debug.Log($"[Seraphima] Отношение {relationship.Trust:0}: улетела, до Эйдена {Vector3.Distance(landing, Host.transform.position):0} м");

            // Стоит на месте: «иди в точку» с бесконечным ожиданием в точке приземления
            if (moveToPointState != null)
            {
                moveToPointState.Begin(landing, float.PositiveInfinity, null);
                self.currentState = moveToPointState;
            }
            else
            {
                self.currentState = idleState;
            }
            IsFlying = false;
        }

        // Точка на NavMesh в leaveDistance от Эйдена, в сторону от него (если там стена — ближе)
        Vector3 FindLeavePoint(Vector3 from)
        {
            Vector3 hostPos = Host.transform.position;
            Vector3 dir = from - hostPos;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
                dir = -Host.transform.forward;
            dir.Normalize();

            for (float distance = leaveDistance; distance >= 8f; distance -= 4f)
            {
                // Прямо от Эйдена, потом немного в стороны
                for (int i = 0; i < 5; i++)
                {
                    float angle = i == 0 ? 0f : (i % 2 == 1 ? 1 : -1) * 35f * ((i + 1) / 2);
                    Vector3 candidate = hostPos + Quaternion.Euler(0f, angle, 0f) * dir * distance;
                    if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                        return hit.position;
                }
            }
            return from;
        }

        void ComeBack()
        {
            IsAway = false;
            if ((self.currentState == moveToPointState || self.currentState == null) && idleState != null)
                self.currentState = idleState; // idle увидит, что Эйден далеко, и побежит к нему
            if (voice != null)
                voice.BarkNode("Seraphima_Return", true);
        }

        // ---------- Решение ----------

        void Think()
        {
            CharacterStatsManager hostStats = HostStats;
            if (hostStats == null || hostStats.isDead)
                return;

            // Отношение ниже -30: в бою не помогает совсем
            if (!CanHelp)
            {
                LastAction = SeraphimaAction.None;
                return;
            }

            float hpLoss = hostStats.maxHealth > 0 ? 1f - (float)hostStats.currentHealth / hostStats.maxHealth : 0f;
            float struggleValue = style != null ? style.Struggle : 0f;
            float aggressionValue = style != null ? style.Aggression : 0.5f;
            float cautionValue = style != null ? style.Caution : 0.5f;

            // Лечение — и в бою, и вне его, но только если она хорошо относится к Эйдену
            float sHeal = CanHeal && healSpell != null && Ready(readyHeal, costHeal)
                ? Mathf.Clamp01((hpLoss - 0.3f) * 1.6f) + 0.3f * struggleValue
                : 0f;

            CharacterStatsManager target = FindTarget(out int enemyCount);
            bool attackOrder = CurrentOrder == SeraphimaOrder.Attack && orderTarget != null;

            float sLight = 0f, sShield = 0f, sDistract = 0f;
            if (target != null)
            {
                bool inRange = Vector3.Distance(transform.position, target.transform.position) <= attackRange;

                // Осторожному игроку нужен урон издалека; по приказу — бьёт всегда, как только может
                if (inRange && attackSpell != null && Ready(readyLight, costLight))
                    sLight = attackOrder ? 1f : 0.4f + 0.4f * cautionValue;
                // Агрессивного и того, кому тяжело, — прикрыть щитом
                sShield = Ready(readyShield, costShield) ? 0.6f * aggressionValue + 0.4f * struggleValue : 0f;
                // Отвлекать, когда врагов несколько
                sDistract = Ready(readyDistract, costDistract) ? (enemyCount >= 2 ? 0.5f : 0.1f) + 0.3f * struggleValue : 0f;
            }

            // Отношение: защищает и лечит охотнее, если доверяет Эйдену
            if (relationship != null)
            {
                float help = relationship.Helpfulness;
                sShield *= help;
                sHeal *= help;
                sDistract *= help;
            }

            SeraphimaAction best = SeraphimaAction.None;
            float bestScore = 0.35f; // ниже порога — ничего не делает
            Pick(ref best, ref bestScore, SeraphimaAction.LightAttack, sLight);
            Pick(ref best, ref bestScore, SeraphimaAction.Shield, sShield);
            Pick(ref best, ref bestScore, SeraphimaAction.Heal, sHeal);
            Pick(ref best, ref bestScore, SeraphimaAction.Distract, sDistract);

            Execute(best, target);
        }

        static void Pick(ref SeraphimaAction best, ref float bestScore, SeraphimaAction a, float s)
        {
            if (s > bestScore)
            {
                best = a;
                bestScore = s;
            }
        }

        bool Ready(float readyAt, float cost) => Time.time >= readyAt && energy != null && energy.Current >= cost;

        void Execute(SeraphimaAction action, CharacterStatsManager target)
        {
            switch (action)
            {
                case SeraphimaAction.LightAttack:
                    if (target == null || caster == null || !energy.TrySpend(costLight)) return;
                    readyLight = Time.time + cdLight;
                    FaceTo(target.transform.position);
                    caster.Cast(attackSpell, target.GetComponent<CharacterManager>());
                    break;

                case SeraphimaAction.Shield:
                    if (!energy.TrySpend(costShield)) return;
                    readyShield = Time.time + cdShield;
                    PlayCastAnimation("Spell_Heal_Start");
                    StartCoroutine(ShieldRoutine(HostStats));
                    break;

                case SeraphimaAction.Heal:
                    if (caster == null || !energy.TrySpend(costHeal)) return;
                    readyHeal = Time.time + cdHeal;
                    caster.Cast(healSpell, Host);
                    break;

                case SeraphimaAction.Distract:
                    if (target == null || !energy.TrySpend(costDistract)) return;
                    readyDistract = Time.time + cdDistract;
                    FaceTo(target.transform.position);
                    PlayCastAnimation("Spell_Throw_Start");
                    if (target.TryGetComponent(out EnemyManager enemy))
                        enemy.currentTarget = selfStats; // враг переключается на неё
                    StartCoroutine(FlashLight(transform, distractColor, 1f, 6f));
                    break;

                default:
                    return;
            }

            LastAction = action;
            if (voice != null)
                voice.Bark(action);
        }

        // Цель: враг из приказа, иначе текущая цель компаньона, иначе ближайший враг рядом с Эйденом
        CharacterStatsManager FindTarget(out int enemyCount)
        {
            enemyCount = 0;
            CharacterStatsManager nearest = null;
            float nearestDistance = float.MaxValue;
            int myTeam = selfStats.teamIDNumber;

            int count = Physics.OverlapSphereNonAlloc(Host.transform.position, senseRadius, hits, characterMask);
            for (int i = 0; i < count; i++)
            {
                CharacterStatsManager stats = hits[i].GetComponentInParent<CharacterStatsManager>();
                if (stats == null || stats.isDead || stats.teamIDNumber == myTeam)
                    continue;

                // Один персонаж может попасть в список несколько раз (несколько коллайдеров)
                bool duplicate = false;
                for (int j = 0; j < i; j++)
                    if (hits[j].GetComponentInParent<CharacterStatsManager>() == stats) { duplicate = true; break; }
                if (duplicate)
                    continue;

                enemyCount++;
                float d = (stats.transform.position - transform.position).sqrMagnitude;
                if (d < nearestDistance)
                {
                    nearestDistance = d;
                    nearest = stats;
                }
            }

            if (CurrentOrder == SeraphimaOrder.Attack && orderTarget != null && !orderTarget.isDead)
                return orderTarget;
            if (self.currentTarget != null && !self.currentTarget.isDead && self.currentTarget.teamIDNumber != myTeam)
                return self.currentTarget;
            return nearest;
        }

        void PlayCastAnimation(string animation)
        {
            if (animatorManager != null)
                animatorManager.PlayTargetAnimation(animation, true);
        }

        void FaceTo(Vector3 point)
        {
            Vector3 d = point - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(d);
        }

        // Щит: на время уменьшает весь входящий урон Эйдена
        IEnumerator ShieldRoutine(CharacterStatsManager hostStats)
        {
            if (hostStats == null)
                yield break;

            hostStats.physicalAbsorptionPercentageModifier += shieldAbsorption;
            hostStats.fireAbsorptionPercentageModifier += shieldAbsorption;
            ShieldActive = true;

            Light glow = CreateLight(hostStats.transform, shieldColor, 4f);
            yield return new WaitForSeconds(shieldSeconds);
            if (glow != null)
                Destroy(glow.gameObject);

            hostStats.physicalAbsorptionPercentageModifier -= shieldAbsorption;
            hostStats.fireAbsorptionPercentageModifier -= shieldAbsorption;
            ShieldActive = false;
        }

        public bool ShieldActive { get; private set; }

        IEnumerator FlashLight(Transform parent, Color color, float seconds, float intensity)
        {
            Light glow = CreateLight(parent, color, intensity);
            yield return new WaitForSeconds(seconds);
            if (glow != null)
                Destroy(glow.gameObject);
        }

        static Light CreateLight(Transform parent, Color color, float intensity)
        {
            GameObject go = new GameObject("Seraphima FX Light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * 1.2f;
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = 4f;
            return light;
        }

        // ---------- Оглушение вместо смерти ----------

        bool PreventDeath()
        {
            selfStats.currentHealth = selfStats.maxHealth;
            lastHealth = selfStats.currentHealth;
            Stun(stunSeconds);
            return true;
        }

        public void Stun(float seconds)
        {
            stunnedUntil = Time.time + seconds;
            StartCoroutine(FlashLight(transform, stunColor, seconds, 3f));
            if (voice != null)
                voice.BarkNode("Seraphima_Stunned");
        }
    }
}
