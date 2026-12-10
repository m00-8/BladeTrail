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

    public enum SlimeKind { Basic, Splitter, Fragment, Golem, Succubus }
    public enum SlimeState { Idle, Chase, Attack, Return, Dead }

    // Whoever owns a group of foes: the slime meadow or one of the hunting grounds.
    public interface IFoeHost
    {
        bool Running { get; }
        bool PlayerHidden { get; }
        Transform Player { get; }
        bool InField(Vector3 p);
        void Contact(FieldSlime a);
        void Cast(FieldSlime a);
        void OnDeath(FieldSlime actor, Vector3 where);
    }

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
        public bool Vulnerable => Alive && field != null && field.Running;
        public float AttackWait => Mathf.Max(0, nextAttack - Time.time);
        public int Generation { get; private set; }
        public float HitRadius => free ? reach : agent.radius;
        // Where an arrow or a skill should look for the body, and how big it is there.
        public float AimHeight => Kind == SlimeKind.Golem ? 1.75f : Kind == SlimeKind.Succubus ? 1.8f : HitRadius;
        public float AimSize => Kind == SlimeKind.Golem ? 1.35f : Kind == SlimeKind.Succubus ? .76f : HitRadius;
        // How high above the feet the health bar sits.
        public float Crown => Kind == SlimeKind.Golem ? 3.75f : Kind == SlimeKind.Succubus ? 3.35f : HitRadius * 2 + .55f;

        NavMeshAgent agent;
        CapsuleCollider body;
        Transform visual;
        MeshRenderer skin;
        MaterialPropertyBlock color;
        IFoeHost field;
        SlimeStats stats;
        // Sculpted foes walk without the meadow's NavMesh.
        bool free; float reach; FoeBody motion; HuntGround ground; float strafe;
        Vector3 size;
        float nextAttack, nextPath, jump, hitFlash;
        bool impacted;
        // The succubus keeps her distance, but whoever walks up to her is struck away with the back of
        // her hand: she steps in, it lands, and she is not ready to do it again for a while.
        bool swat; float nextSwat;
        const float SwatRange = 3.1f, SwatTime = .8f, SwatCooldown = 3.2f;
        // Thrown by a blow (an ultimate): it slides off along the ground, slowing, and does nothing else
        // until it has stopped. A strike in progress is broken off.
        Vector3 knock;
        const float KnockDrag = 5f;

        // Sends it sliding: `push` is its speed at the start, and it slides about a fifth of that far.
        public void Shove(Vector3 push)
        {
            if (!Alive) return;
            push.y = 0;
            knock += push;
            if (State == SlimeState.Attack) { State = SlimeState.Chase; nextAttack = Time.time + stats.attackCooldown; }
        }

        // One frame of the slide. True while it is still sliding.
        bool Knocked()
        {
            if (knock.sqrMagnitude < .09f) { knock = Vector3.zero; return false; }
            // The exact share of the slide this frame covers, so it goes the same way at any frame rate.
            float dt = Time.deltaTime, keep = Mathf.Exp(-KnockDrag * dt);
            Vector3 step = knock * ((1 - keep) / KnockDrag);
            knock *= keep;
            if (free)
            {
                Vector3 next = transform.position + step;
                if (ground.CanStand(next, reach)) transform.position = next; else knock = Vector3.zero;
            }
            else if (agent.isOnNavMesh) agent.Move(step);
            hitFlash = Mathf.Max(0, hitFlash - dt);
            return true;
        }

        internal void ConfigureFoe(HuntGround owner, GameObject art)
        {
            field = owner; ground = owner; free = true;
            agent = GetComponent<NavMeshAgent>();
            agent.enabled = false;
            body = GetComponent<CapsuleCollider>();
            body.isTrigger = true;
            visual = Instantiate(art, transform).transform;
            visual.name = "Visual";
            motion = visual.GetComponent<FoeBody>();
            if (!motion) motion = visual.gameObject.AddComponent<FoeBody>();
        }

        internal void SpawnFoe(SlimeKind kind, Vector3 position, SlimeStats settings, int hp, Transform player)
        {
            Kind = kind; stats = settings; Target = null; Home = position;
            Maximum = Health = Mathf.Max(1, hp);
            Generation++; knock = Vector3.zero;
            reach = kind == SlimeKind.Golem ? 1.2f : .6f;
            float tall = kind == SlimeKind.Golem ? 3.3f : 2.85f;
            body.radius = reach; body.height = tall; body.center = Vector3.up * tall * .5f;
            Vector3 look = field.PlayerHidden ? Vector3.zero : player.position - position; look.y = 0;
            transform.SetPositionAndRotation(position, look.sqrMagnitude > .01f ? Quaternion.LookRotation(look) : Quaternion.identity);
            State = SlimeState.Idle;
            nextAttack = Time.time + 1.2f; jump = hitFlash = 0; impacted = false;
            swat = false; nextSwat = Time.time + 1f;
            strafe = (GetInstanceID() & 1) == 0 ? 1 : -1;
            gameObject.SetActive(true);
        }

        // A straight step, refused if it would leave the ground or walk into the thing in its middle.
        bool Step(Vector3 towards, float speed)
        {
            Vector3 d = towards - transform.position; d.y = 0;
            if (d.sqrMagnitude < .0004f) return false;
            Vector3 next = transform.position + d.normalized * Mathf.Min(d.magnitude, speed * Time.deltaTime);
            if (!ground.CanStand(next, reach)) return false;
            transform.position = next;
            return true;
        }

        void Face(Vector3 towards, float rate)
        {
            Vector3 d = towards - transform.position; d.y = 0;
            if (d.sqrMagnitude < .001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), rate * Time.deltaTime);
        }

        void FreeUpdate()
        {
            if (Knocked()) { if (motion) motion.Pose(Kind, -1, Mathf.Max(hitFlash, .08f), 0, Time.deltaTime); return; }
            var player = field.Player;
            Vector3 p = player.position, here = transform.position;
            float d = Distance(p, here);
            bool allowed = !field.PlayerHidden && field.InField(p);
            bool golem = Kind == SlimeKind.Golem;
            float moving = 0;
            if ((State == SlimeState.Chase || State == SlimeState.Attack) && (!allowed || d > stats.abandon)) { State = SlimeState.Return; Target = null; }
            if (State == SlimeState.Return)
            {
                Face(Home, 160);
                if (!Step(Home, stats.speed) || Distance(Home, transform.position) < .4f) State = SlimeState.Idle;
                else moving = 1;
                if (allowed && d <= stats.detection) { State = SlimeState.Chase; Target = player; }
            }
            else if (State == SlimeState.Idle)
            {
                if (allowed && d <= stats.detection) { State = SlimeState.Chase; Target = player; }
            }
            else if (State == SlimeState.Chase)
            {
                Face(p, golem ? 110 : 260);
                if (golem)
                {
                    if (d <= stats.attackRange) { if (Time.time >= nextAttack) { State = SlimeState.Attack; jump = 0; impacted = false; } }
                    else if (Step(p, stats.speed)) moving = 1;
                }
                else
                {
                    // Keeps the player at throwing distance, drifting sideways while she waits.
                    Vector3 away = here - p; away.y = 0; away.Normalize();
                    Vector3 side = Vector3.Cross(Vector3.up, away) * strafe;
                    if (d > 10.5f) { if (Step(p, stats.speed)) moving = 1; }
                    else if (d < 6f) { if (Step(here + away * 3 + side, stats.speed)) moving = 1; else strafe = -strafe; }
                    else if (Step(here + side * 3, stats.speed * .45f)) moving = .5f; else strafe = -strafe;
                    // Someone at arm's length is swatted away before anything else.
                    if (d <= SwatRange && Time.time >= nextSwat) { State = SlimeState.Attack; swat = true; jump = 0; impacted = false; ground.Swing(this); }
                    else if (d <= stats.attackRange && Time.time >= nextAttack) { State = SlimeState.Attack; swat = false; jump = 0; impacted = false; }
                }
            }
            else if (State == SlimeState.Attack)
            {
                jump += Time.deltaTime;
                if (golem)
                {
                    if (jump < .8f) Face(p, 70);
                    if (!impacted && jump >= 1.15f)
                    {
                        impacted = true;
                        // The fists land in front of it: close and roughly ahead.
                        Vector3 to = p - here; to.y = 0;
                        if (d <= stats.attackRange + .6f && Vector3.Dot(to.normalized, transform.forward) > .35f) field.Contact(this);
                    }
                    if (jump >= 1.9f) { State = SlimeState.Chase; nextAttack = Time.time + stats.attackCooldown; }
                }
                else if (swat)
                {
                    // She turns on them and steps in until the hand lands.
                    if (jump < FoeBody.SwatLands)
                    {
                        Face(p, 480);
                        if (d > 1.9f && Step(p, 3.6f)) moving = 1;
                    }
                    if (!impacted && jump >= FoeBody.SwatLands)
                    {
                        impacted = true;
                        Vector3 to = p - here; to.y = 0;
                        if (d <= FoeBody.SwatReach && Vector3.Dot(to.normalized, transform.forward) > .2f) field.Contact(this);
                    }
                    if (jump >= SwatTime)
                    {
                        State = SlimeState.Chase; nextSwat = Time.time + SwatCooldown;
                        nextAttack = Mathf.Max(nextAttack, Time.time + .7f);
                    }
                }
                else
                {
                    Face(p, 300);
                    if (!impacted && jump >= .55f) { impacted = true; field.Cast(this); }
                    if (jump >= .95f) { State = SlimeState.Chase; nextAttack = Time.time + stats.attackCooldown; }
                }
            }
            hitFlash = Mathf.Max(0, hitFlash - Time.deltaTime);
            if (motion) motion.Pose(Kind, State == SlimeState.Attack ? jump : -1, hitFlash, moving, Time.deltaTime, swat);
        }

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
            Generation++; knock = Vector3.zero;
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
            // Poison continues during concealment without revealing the player's position.
            if (free && !field.PlayerHidden && State != SlimeState.Attack && Health > 0) { State = SlimeState.Chase; Target = field.Player; }
            if (Health == 0)
            {
                var where = transform.position;
                Despawn();
                field.OnDeath(this, where);
            }
            return true;
        }

        internal void Despawn()
        {
            State = SlimeState.Dead;
            if (!free && agent && agent.isOnNavMesh) { agent.ResetPath(); agent.isStopped = true; }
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
            if(!free && agent.isOnNavMesh)Go(Home);
        }

        void Update()
        {
            if (!Alive || !field.Running) return;
            if (free) { FreeUpdate(); return; }
            if (!agent.isOnNavMesh) return;
            if (Knocked())
            {
                // Squashed flat by the blow while it slides.
                if (agent.hasPath) agent.ResetPath();
                nextPath = 0;
                float flat = .12f + hitFlash;
                visual.localPosition = Vector3.zero;
                visual.localScale = Vector3.Scale(size, new Vector3(1 + flat, 1 - flat, 1 + flat));
                return;
            }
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
