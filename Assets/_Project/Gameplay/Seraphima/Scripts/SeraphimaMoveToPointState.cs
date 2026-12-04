using UnityEngine;

namespace SG {
    // Серафима: приказ «иди туда». Бежит по NavMesh в точку, стоит там holdSeconds и возвращается к Эйдену.
    // Движение — как у CompanionStateFollowHost (поворот по пути NavMesh + Vertical = 1 в аниматоре).
    public class SeraphimaMoveToPointState : State
    {
        public State idleState;
        [Tooltip("На каком расстоянии от точки она считается дошедшей")]
        public float arriveDistance = 1.2f;

        Vector3 point;
        float holdSeconds;
        float holdUntil;
        bool arrived;
        SeraphimaBrain brain;

        public bool Arrived => arrived;
        public Vector3 Point => point;

        public void Begin(Vector3 destination, float hold, SeraphimaBrain owner)
        {
            point = destination;
            holdSeconds = hold;
            brain = owner;
            arrived = false;
        }

        public override State Tick(EnemyManager enemy, EnemyStatsManager enemyStats, EnemyAnimatorManager enemyAnimatorManager)
        {
            Animator anim = enemyAnimatorManager.anim;

            if (enemy.isInteracting)
            {
                anim.SetFloat("Vertical", 0, 0.1f, Time.deltaTime);
                return this;
            }

            if (!arrived)
            {
                Vector3 flat = point - enemy.transform.position;
                flat.y = 0f;
                if (flat.magnitude <= arriveDistance)
                {
                    arrived = true;
                    holdUntil = Time.time + holdSeconds;
                }
                else
                {
                    RotateAlongNavMeshPath(enemy, point);
                    anim.SetFloat("Vertical", 1, 0.1f, Time.deltaTime);
                    anim.SetFloat("Horizontal", 0, 0.1f, Time.deltaTime);
                    return this;
                }
            }

            // Стоит в точке
            anim.SetFloat("Vertical", 0, 0.1f, Time.deltaTime);
            anim.SetFloat("Horizontal", 0, 0.1f, Time.deltaTime);

            if (Time.time < holdUntil)
                return this;

            if (brain != null)
                brain.OnMoveOrderFinished();
            return idleState;
        }
    }
}
