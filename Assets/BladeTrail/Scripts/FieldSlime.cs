using System;
using UnityEngine;
using UnityEngine.AI;

namespace BladeTrail
{
    [Serializable]
    public sealed class SlimeStats
    {
        [Min(1)] public int health = 42;
        [Min(.2f)] public float detection = 10, abandon = 16, leash = 20;
        [Min(.1f)] public float speed = 2, attackRange = 1.5f, attackCooldown = 2;
        public void Validate()
        {
            health = Mathf.Max(1,health);
            detection = Mathf.Max(.2f,detection);
            abandon = Mathf.Max(detection+.1f,abandon);
            leash = Mathf.Max(.2f,leash);
            speed = Mathf.Max(.1f,speed);
            attackRange = Mathf.Clamp(attackRange,.1f,detection);
            attackCooldown = Mathf.Max(.1f,attackCooldown);
        }
    }

    public enum SlimeKind { Basic, Splitter, Fragment }
    public enum SlimeState { Idle, Chase, Attack, Return, Dead }

    [RequireComponent(typeof(NavMeshAgent), typeof(CapsuleCollider))]
    public sealed class FieldSlime : MonoBehaviour, ICombatReceiver
    {
        public SlimeKind Kind { get; private set; }
        public SlimeState State { get; private set; } = SlimeState.Dead;
        public int Health { get; private set; }
        public int Maximum { get; private set; }
        public Vector3 Home { get; private set; }
        public Transform Target { get; private set; }
        public bool Alive => State != SlimeState.Dead;
        public bool CanSplit => Alive && Kind == SlimeKind.Splitter;
        public Transform Location => transform;
        public bool Vulnerable => Alive && field && field.Running;
        public float AttackWait => Mathf.Max(0, nextAttack - Time.time);
        public int Generation { get; private set; }
        public float HitRadius => agent.radius;

        NavMeshAgent agent;
        CapsuleCollider body;
        Transform visual;
        MeshRenderer skin;
        MaterialPropertyBlock color;
        SlimeField field;
        SlimeStats stats;
        Vector3 size;
        float nextAttack, nextPath, jump, hitFlash;
        bool impacted;

        internal void Configure(SlimeField owner, MeshFilter template)
        {
            field = owner;
            agent = GetComponent<NavMeshAgent>();
            body = GetComponent<CapsuleCollider>();
            body.isTrigger = true;
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);
            visual.gameObject.AddComponent<MeshFilter>().sharedMesh = template.sharedMesh;
            skin = visual.gameObject.AddComponent<MeshRenderer>();
            skin.sharedMaterials = template.GetComponent<MeshRenderer>().sharedMaterials;
            color = new MaterialPropertyBlock();
        }

        internal bool Spawn(SlimeKind kind, Vector3 position, SlimeStats settings, int hp, Transform player, int agentType)
        {
            Kind = kind;
            stats = settings;
            Target = null;
            Home = position;
            Maximum = Health = Mathf.Max(1, hp);
            Generation++;
            float scale = kind == SlimeKind.Splitter ? 1.8f : kind == SlimeKind.Fragment ? .92f : 1.15f;
            size = Vector3.one * scale;
            agent.agentTypeID = agentType;
            agent.radius = kind == SlimeKind.Splitter ? .76f : .5f;
            agent.height = scale;
            agent.speed = Mathf.Max(.1f, stats.speed);
            agent.acceleration = 10;
            agent.angularSpeed = 300;
            agent.stoppingDistance = .12f;
            agent.avoidancePriority = 32 + Mathf.Abs(GetInstanceID() % 28);
            body.radius = agent.radius; body.height = scale; body.center = Vector3.up * scale * .5f;
            transform.SetPositionAndRotation(position, Quaternion.identity);
            visual.localPosition = Vector3.zero; visual.localScale = size;
            color.Clear();
            if (kind == SlimeKind.Splitter) color.SetColor("_Color", new Color(.64f,.32f,.9f));
            skin.SetPropertyBlock(color);
            State = SlimeState.Idle;
            gameObject.SetActive(true);
            if (!agent.isOnNavMesh || !agent.Warp(position)) { Despawn(); return false; }
            agent.isStopped = false; agent.ResetPath();
            nextAttack = Time.time + .6f; nextPath = jump = hitFlash = 0; impacted = false;
            return true;
        }

        public bool TakeDamage(int amount)
        {
            if (!Alive || amount <= 0 || !field.Running) return false;
            Health = Mathf.Max(0, Health - amount);
            hitFlash = .16f;
            if (Health == 0)
            {
                var where = transform.position;
                var kind = Kind;
                Despawn();
                field.OnDeath(kind, where);
            }
            return true;
        }

        internal void Despawn()
        {
            State = SlimeState.Dead;
            if (agent && agent.isOnNavMesh) { agent.ResetPath(); agent.isStopped = true; }
            Target = null;
            gameObject.SetActive(false);
        }

        static float Distance(Vector3 a, Vector3 b)
        {
            a.y = b.y;
            return Vector3.Distance(a, b);
        }

        void Go(Vector3 p)
        {
            if (Time.time < nextPath) return;
            nextPath = Time.time + .24f;
            agent.isStopped = false;
            p.y=Home.y;
            if (NavMesh.SamplePosition(p,out var hit,1.5f,agent.areaMask)) agent.SetDestination(hit.position);
        }

        internal void LosePlayer()
        {
            if(State!=SlimeState.Chase && State!=SlimeState.Attack)return;
            impacted=true;
            jump=0;
            ReturnHome();
        }

        void ReturnHome()
        {
            State = SlimeState.Return;
            Target = null;
            nextPath = 0;
            Go(Home);
        }

        void Update()
        {
            if (!Alive || !field.Running || !agent.isOnNavMesh) return;
            var player = field.Player;
            var p = player.position;
            float d = Distance(p, transform.position);
            float homeDistance = Distance(Home, transform.position);
            bool allowed = !field.PlayerHidden && field.InField(p) && Distance(Home, p) <= stats.leash;
            if ((State == SlimeState.Chase || State == SlimeState.Attack) &&
                (!allowed || d > Mathf.Max(stats.detection + .1f, stats.abandon) || homeDistance > stats.leash))
                ReturnHome();
            if (State == SlimeState.Return)
            {
                Go(Home);
                if (homeDistance < .45f) { agent.ResetPath(); agent.isStopped = true; State = SlimeState.Idle; }
            }
            else if (State == SlimeState.Idle)
            {
                Target = null;
                if (allowed && d <= stats.detection) { State = SlimeState.Chase; Target = player; nextPath = 0; }
            }
            else if (State == SlimeState.Chase)
            {
                if (d <= stats.attackRange)
                {
                    agent.isStopped = true;
                    if (Time.time >= nextAttack) { State = SlimeState.Attack; jump = 0; impacted = false; }
                }
                else Go(p);
            }
            else if (State == SlimeState.Attack)
            {
                jump += Time.deltaTime;
                if (!impacted && jump >= 1.06f)
                {
                    impacted = true;
                    if (d <= stats.attackRange + .18f) field.Contact(this);
                }
                if (jump >= 1.4f) { State = SlimeState.Chase; nextAttack = Time.time + stats.attackCooldown; nextPath = 0; }
            }

            var direction = p - transform.position;
            direction.y = 0;
            if (State == SlimeState.Attack && direction.sqrMagnitude > .001f)
                transform.rotation = Quaternion.LookRotation(direction);
            float arc = State == SlimeState.Attack ? Mathf.Sin(Mathf.PI * Mathf.Clamp01((jump-.7f)/.7f)) : 0;
            hitFlash = Mathf.Max(0, hitFlash - Time.deltaTime);
            float squash = .07f * Mathf.Sin(Time.time*4 + GetInstanceID()) + hitFlash + arc*.18f;
            visual.localPosition = new Vector3(0, arc*.75f, arc*.32f);
            visual.localScale = Vector3.Scale(size, new Vector3(1+squash, 1-squash, 1+squash));
        }
    }
}
