using System;
using UnityEngine;

namespace LevelsKit {
    // Связь уровней с персонажем вашей игры. Уровни ничего не знают о вашем контроллере:
    //  • персонаж — объект с тегом Player (или зарегистрируйте свой через LevelsPlayer.Register);
    //  • на время разговора и перехода между уровнями персонажу шлётся сообщение OnLevelsControl(bool enabled)
    //    — примите его в своём контроллере и отключите/включите управление.
    //    Можно и иначе: подпишитесь на LevelsPlayer.ControlChanged;
    //  • после телепорта (переход через вход) персонажу шлётся OnLevelsTeleported() — например, чтобы поставить камеру.
    public static class LevelsPlayer
    {
        static Transform registered;

        public static event Action<bool> ControlChanged;
        public static event Action<Transform> Teleported;

        public static void Register(Transform player) => registered = player;

        public static Transform Find()
        {
            if (registered != null)
                return registered;
            GameObject tagged = GameObject.FindWithTag("Player");
            return tagged != null ? tagged.transform : null;
        }

        public static void SetControl(bool enabled)
        {
            Transform player = Find();
            if (player != null)
                player.SendMessage("OnLevelsControl", enabled, SendMessageOptions.DontRequireReceiver);
            ControlChanged?.Invoke(enabled);
        }

        public static void Teleport(Vector3 position, Quaternion rotation)
        {
            Transform player = Find();
            if (player == null)
                return;
            CharacterController controller = player.GetComponent<CharacterController>();
            bool was = controller != null && controller.enabled;
            if (controller != null)
                controller.enabled = false;
            Rigidbody body = player.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic)
                body.linearVelocity = Vector3.zero;
            player.SetPositionAndRotation(position, rotation);
            if (controller != null)
                controller.enabled = was;
            player.SendMessage("OnLevelsTeleported", SendMessageOptions.DontRequireReceiver);
            Teleported?.Invoke(player);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            registered = null;
            ControlChanged = null;
            Teleported = null;
        }
    }
}
