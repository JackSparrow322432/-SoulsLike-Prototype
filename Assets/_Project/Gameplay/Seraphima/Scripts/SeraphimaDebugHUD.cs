using UnityEngine;

namespace SG {
    // Серафима: отладочные цифры в правом верхнем углу (выключается галочкой на объекте или клавишей F1)
    public class SeraphimaDebugHUD : MonoBehaviour
    {
        [SerializeField] CharacterStatsManager aiden;
        [SerializeField] SeraphimaEnergy energy;
        [SerializeField] SeraphimaBrain brain;
        [SerializeField] PlayerStyleTracker style;
        [SerializeField] SeraphimaRelationship relationship;
        [SerializeField] SeraphimaCommander commander;
        [SerializeField] bool visible = true;

        static readonly string[] TierNames = { "Враждебна", "Насторожена", "Доверяет", "Привязана" };

        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame)
                visible = !visible;

            // Отладка отношения: F2 — минус 25, F3 — плюс 25
            if (kb != null && relationship != null)
            {
                if (kb.f2Key.wasPressedThisFrame) relationship.Change(-25f);
                if (kb.f3Key.wasPressedThisFrame) relationship.Change(25f);
            }
        }

        void OnGUI()
        {
            if (!visible || brain == null)
                return;

            GUILayout.BeginArea(new Rect(Screen.width - 360, 10, 350, 330), GUI.skin.box);
            GUILayout.Label("Серафима  (F1 — скрыть)");
            if (aiden != null)
                GUILayout.Label($"Эйден HP: {aiden.currentHealth}/{aiden.maxHealth}" + (brain.ShieldActive ? "  [ЩИТ]" : ""));
            if (energy != null)
                GUILayout.Label($"Энергия Серафимы: {energy.Current:0}");
            GUILayout.Label($"Последнее действие: {brain.LastAction}" + (brain.IsStunned ? "  [ОГЛУШЕНА]" : ""));
            if (relationship != null)
            {
                GUILayout.Label($"Отношение: {relationship.Trust:0} — {TierNames[(int)relationship.Tier]}");
                GUILayout.Label($"Убито Эйденом: {relationship.AidenKills}");
                if (brain.IsAway)
                    GUILayout.Label("Помощь: УЛЕТЕЛА (вернётся, если отношение > -100)");
                else
                    GUILayout.Label(relationship.CanHelp
                        ? "Помощь в бою: да"
                        : $"Помощь в бою: нет (нужно {relationship.HelpTrust:0})");
                GUILayout.Label(relationship.CanHeal
                    ? "Лечение: да"
                    : $"Лечение: нет (нужно {relationship.HealTrust:0})");
                GUILayout.Label(relationship.CanCommand
                    ? "Приказы: зажать Q — прицел, E — приказ"
                    : $"Приказы: нет (нужно {relationship.CommandTrust:0})");
            }
            GUILayout.Label("F2 / F3 — отношение −25 / +25");
            if (brain.CurrentOrder != SeraphimaOrder.None)
                GUILayout.Label($"Выполняет приказ: {(brain.CurrentOrder == SeraphimaOrder.Attack ? "атаковать" : "идти в точку")}");
            if (commander != null && commander.Aiming)
                GUILayout.Label("[ПРИЦЕЛ]");
            if (style != null)
                GUILayout.Label($"Агрессия: {style.Aggression:0.00}  Осторожность: {style.Caution:0.00}  Трудно: {style.Struggle:0.00}");
            GUILayout.EndArea();
        }
    }
}
