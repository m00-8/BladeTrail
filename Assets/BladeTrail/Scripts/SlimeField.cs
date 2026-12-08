using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace BladeTrail
{
    [DisallowMultipleComponent]
    public sealed class SlimeField : MonoBehaviour, IFoeHost
    {
        void IFoeHost.Cast(FieldSlime a) {}
        void IFoeHost.OnDeath(FieldSlime actor, Vector3 where)
        {
            if(!Running)return;
            FoeKilled?.Invoke(actor);
            OnDeath(actor.Kind, where);
        }
        public bool spawnEnabled = true, repeatTest = true;
        [Range(1,4)] public int basicLimit = 4;
        [Range(1,2)] public int splitterLimit = 2;
        [Range(0,4)] public int initialBasic = 2;
        [Range(0,2)] public int initialSplitters = 1;
        [Min(.25f)] public float basicInterval = 5, splitterInterval = 10;
        [Min(0)] public float minimumPlayerDistance = 5;
        [Tooltip("생존 분열형 한 마리마다 대기열 두 자리를 예약합니다.")]
        [Min(2)] public int fragmentCapacity = 8;
        [Min(1)] public int fragmentHealth = 26;
        public SlimeStats basic = new SlimeStats();
        public SlimeStats splitter = new SlimeStats { health=70, detection=12, abandon=18, speed=1.6f, attackRange=2f };
        public MeshFilter slimeModel;
        public NavMeshSurface surface;
        public Transform[] spawnPoints;
        [Tooltip("World XZ bounds of the meadow")] public Rect fieldBounds = new Rect(-22, 27, 44, 31);
        public event Action<FieldSlime> PlayerHit;
        public event Action PopulationReset;
        public bool Owns(FieldSlime actor)=>pool.Contains(actor);
        public event Action<WarriorRun.Zone> StageChanged;
        public event Action SlimeKilled;
        internal event Action<FieldSlime> FoeKilled;
        public bool Running { get; private set; }
        public Transform Player { get; private set; }
        public int PendingFragments => fragments.Count;
        public IReadOnlyList<FieldSlime> Pool => pool;
        readonly List<FieldSlime> pool = new List<FieldSlime>(6);
        readonly Queue<Vector3> fragments = new Queue<Vector3>(4);
        NavMeshPath path;
        WarriorRun.Zone phase;
        int basicDebt, splitterDebt, cursor;
        float nextBasic, nextSplitter, nextFragment, nextBirth;
        bool initialSplitterTurn, repeating;
        bool splitWasBlocked, lastAuto;
        readonly int[] failures = new int[3];
        readonly string[] reasons = new string[3];
        public string SpawnIssue => reasons[(int)SlimeKind.Fragment] ?? reasons[(int)SlimeKind.Basic] ?? reasons[(int)SlimeKind.Splitter];
        public int FailedAttempts(SlimeKind kind) => failures[(int)kind];

        void OnValidate() { ValidateSettings(); }

        void ValidateSettings()
        {
            basicLimit = Mathf.Clamp(basicLimit,1,4);
            splitterLimit = Mathf.Clamp(splitterLimit,1,2);
            initialBasic = Mathf.Clamp(initialBasic,0,basicLimit);
            initialSplitters = Mathf.Clamp(initialSplitters,0,splitterLimit);
            int minimum = splitterLimit * 2;
            if(fragmentCapacity < minimum)
            {
                fragmentCapacity = minimum;
                Debug.LogWarning("분열 대기열을 " + minimum + "칸으로 조정했습니다. 분열형 한 마리는 두 칸을 예약합니다.",this);
            }
            fragmentHealth = Mathf.Max(1,fragmentHealth);
            minimumPlayerDistance = Mathf.Max(0,minimumPlayerDistance);
            basicInterval = BasicDelay;
            splitterInterval = SplitDelay;
            basic.Validate();
            splitter.Validate();
        }

        public bool InField(Vector3 p) => fieldBounds.Contains(new Vector2(p.x,p.z));

        public void Begin(Transform player)
        {
            End();
            ValidateSettings();
            if (!surface || !surface.navMeshData || !slimeModel)
            { Debug.LogError("슬라임 들판의 베이크 데이터와 모델을 확인하세요.", this); return; }
            path = path ?? new NavMeshPath();
            Player = player;
            if (pool.Count == 0)
            {
                for (int i=0;i<6;i++)
                {
                    var root = new GameObject("Field slime " + (i+1));
                    root.SetActive(false);
                    root.transform.SetParent(transform,false);
                    var actor = root.AddComponent<FieldSlime>();
                    actor.Configure(this, slimeModel);
                    pool.Add(actor);
                }
            }
            ValleyWalk.FieldActors = pool;
            Running = true; repeating = repeatTest;
            SetPhase(WarriorRun.Zone.Small);
            basicDebt = repeating ? Mathf.Clamp(initialBasic,0,BasicCap) : 1;
            splitterDebt = repeating ? Mathf.Clamp(initialSplitters,0,SplitCap) : 0;
            nextBasic = Time.time + (basicDebt>0 ? 0 : BasicDelay); nextSplitter = Time.time + (splitterDebt>0 ? 0 : SplitDelay);
            nextBirth = nextFragment = Time.time;
            cursor = 0; initialSplitterTurn = false;
            lastAuto = spawnEnabled; splitWasBlocked = false;
            if(repeating && !spawnEnabled) ResetTimers();
        }

        public int BasicCap => Mathf.Clamp(basicLimit,1,4);
        public int SplitCap => Mathf.Clamp(splitterLimit,1,2);
        float BasicDelay => Mathf.Max(.25f,basicInterval);
        float SplitDelay => Mathf.Max(.25f,splitterInterval);

        public void End()
        {
            PopulationReset?.Invoke();
            Running=false;
            if(ValleyWalk.FieldActors==pool) ValleyWalk.FieldActors=null;
            foreach (var a in pool) if (a && a.Alive) a.Despawn();
            Array.Clear(failures,0,failures.Length); Array.Clear(reasons,0,reasons.Length);
            fragments.Clear(); basicDebt=splitterDebt=0; Player=null;
        }

        void OnDisable() { End(); }

        void SetPhase(WarriorRun.Zone value) { phase=value; StageChanged?.Invoke(value); }

        public int Count(bool split)
        {
            int count=0;
            foreach(var a in pool) if(a.Alive && (a.Kind==SlimeKind.Splitter)==split) count++;
            return count;
        }

        public FieldSlime Aim(Vector3 feet, Vector3 forward, float reach)
        {
            FieldSlime best=null;
            float score=float.NegativeInfinity;
            forward.y=0; forward.Normalize();
            foreach(var a in pool)
            {
                if(!a.Alive) continue;
                var dir=a.transform.position-feet; dir.y=0;
                float d=dir.magnitude;
                float dot=Vector3.Dot(forward,dir.normalized);
                if(d>reach || (d>.35f && dot<=.24f)) continue;
                float rank=dot*3-d*.2f;
                if(rank>score){score=rank;best=a;}
            }
            return best;
        }

        public bool PlayerHidden {get; private set;}
        public void SetPlayerHidden(bool hidden)
        {
            PlayerHidden=hidden;
            if(hidden)foreach(var actor in pool)actor.LosePlayer();
        }

        public void Contact(FieldSlime a) { if(Running && !PlayerHidden && a.Alive && a.State==SlimeState.Attack) PlayerHit?.Invoke(a); }

        internal void OnDeath(SlimeKind kind, Vector3 where)
        {
            if(!Running) return;
            SlimeKilled?.Invoke();
            if(kind==SlimeKind.Splitter && Count(true)==SplitCap-1) nextSplitter=Time.time+SplitDelay;
            if(kind!=SlimeKind.Splitter && Count(false)==BasicCap-1) nextBasic=Time.time+BasicDelay;
            if(kind==SlimeKind.Splitter)
            {
                fragments.Enqueue(where); fragments.Enqueue(where);
                if(!repeating) SetPhase(WarriorRun.Zone.Twins);
            }
            else if(!repeating && phase==WarriorRun.Zone.Small)
            {
                splitterDebt=1; nextSplitter=Time.time; SetPhase(WarriorRun.Zone.Large);
            }
            else if(!repeating && phase==WarriorRun.Zone.Twins && fragments.Count==0 && Count(false)==0)
            {
                Running=false; SetPhase(WarriorRun.Zone.Road);
            }
        }

        bool HasSplitReservation(int alive) => PendingFragments + (alive + 1) * 2 <= fragmentCapacity;

        void ResetTimers()
        {
            nextBasic = Time.time + BasicDelay;
            nextSplitter = Time.time + SplitDelay;
            basicDebt = splitterDebt = 0;
        }

        void Update()
        {
            if (!Running || !Player) return;
            if (repeatTest != repeating) Begin(Player);
            int basics = Count(false), splits = Count(true);
            // Inspector edits during a fight must honour seats already promised.
            basicLimit = Mathf.Max(BasicCap, basics);
            splitterLimit = Mathf.Max(SplitCap, splits);
            int promised = PendingFragments + splits * 2;
            if (fragmentCapacity < promised)
            {
                fragmentCapacity = promised;
                Debug.LogWarning("이미 예약된 분열체가 있어 대기열을 " + promised + "칸으로 유지합니다.",this);
            }
            if (lastAuto != spawnEnabled)
            {
                lastAuto = spawnEnabled;
                if (repeating) ResetTimers();
            }
            float now = Time.time;
            bool blocked = !HasSplitReservation(splits);
            if (splitWasBlocked && !blocked) nextSplitter = now + SplitDelay;
            splitWasBlocked = blocked;
            if (now < nextBirth) return;
            if (PendingFragments > 0 && basics < BasicCap && now >= nextFragment)
            {
                bool born = Birth(SlimeKind.Fragment,fragments.Peek());
                if (born) fragments.Dequeue();
                nextFragment = now + (born ? .18f : RetryDelay(SlimeKind.Fragment));
                nextBirth = now + .18f;
                return;
            }
            bool basicDue = basics < BasicCap && PendingFragments == 0 && (basicDebt > 0 || (repeating && spawnEnabled)) && now >= nextBasic;
            bool splitDue = splits < SplitCap && !blocked && (splitterDebt > 0 || (repeating && spawnEnabled)) && now >= nextSplitter;
            if (!basicDue && !splitDue) return;
            bool split = splitDue && (!basicDue || initialSplitterTurn);
            var kind = split ? SlimeKind.Splitter : SlimeKind.Basic;
            bool ok = Birth(kind,Vector3.zero);
            if (split)
            {
                if (ok && splitterDebt > 0) splitterDebt--;
                nextSplitter = now + (!ok ? RetryDelay(kind) : splitterDebt > 0 ? .18f : SplitDelay);
            }
            else
            {
                if (ok && basicDebt > 0) basicDebt--;
                nextBasic = now + (!ok ? RetryDelay(kind) : basicDebt > 0 ? .18f : BasicDelay);
            }
            initialSplitterTurn = !split;
            nextBirth = now + .18f;
        }

        float RetryDelay(SlimeKind kind) => Mathf.Min(8, 1 << Mathf.Min(3,failures[(int)kind]-1));

        bool Birth(SlimeKind kind, Vector3 parent, bool manual=false)
        {
            int seed = cursor;
            cursor = (cursor + 1) % 65521;
            var filter = new NavMeshQueryFilter { agentTypeID=surface.agentTypeID, areaMask=NavMesh.AllAreas };
            Vector3 center = new Vector3(fieldBounds.center.x,0,fieldBounds.center.y);
            bool connected = NavMesh.SamplePosition(center,out var anchor,3f,filter);
            Vector3 player = Player.position;
            float farX = Mathf.Max(Mathf.Abs(player.x-fieldBounds.xMin),Mathf.Abs(player.x-fieldBounds.xMax));
            float farZ = Mathf.Max(Mathf.Abs(player.z-fieldBounds.yMin),Mathf.Abs(player.z-fieldBounds.yMax));
            bool impossible = farX*farX + farZ*farZ < minimumPlayerDistance*minimumPlayerDistance;
            if (connected && !impossible)
            {
                int marks = spawnPoints == null ? 0 : spawnPoints.Length;
                int rings = kind == SlimeKind.Fragment ? 32 : 0;
                for (int i=0; i<rings+marks+48; i++)
                {
                    Vector3 candidate;
                    if (i < rings)
                    {
                        float angle = seed*1.7f + i*2.399963f;
                        float radius = i<12 ? 1.3f+i*.23f : 4.5f+(i-12)*.62f;
                        candidate = parent + new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*radius;
                    }
                    else if (i < rings+marks)
                    {
                        var mark = spawnPoints[(seed+i-rings)%marks];
                        if (!mark) continue;
                        candidate = mark.position;
                    }
                    else
                    {
                        int index = seed*48+i-rings-marks+1;
                        candidate = new Vector3(fieldBounds.xMin+Mathf.Repeat(index*.618034f,1)*fieldBounds.width,
                            center.y,fieldBounds.yMin+Mathf.Repeat(index*.754878f,1)*fieldBounds.height);
                    }
                    if (!NavMesh.SamplePosition(candidate,out var hit,1f,filter) || !InField(hit.position)) continue;
                    var p = hit.position;
                    Vector2 delta = new Vector2(p.x-player.x,p.z-player.z);
                    if (delta.sqrMagnitude < minimumPlayerDistance*minimumPlayerDistance || !ValleyWalk.Walkable(p.x,p.z)) continue;
                    if (!ClearOfSlimes(p,kind) || !NavMesh.CalculatePath(p,anchor.position,filter,path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    var settings = kind==SlimeKind.Splitter ? splitter : basic;
                    foreach (var a in pool)
                    {
                        if (a.Alive) continue;
                        if (a.Spawn(kind,p,settings,kind==SlimeKind.Fragment?fragmentHealth:settings.health,Player,surface.agentTypeID))
                        {
                            failures[(int)kind]=0;
                            reasons[(int)kind]=null;
                            return true;
                        }
                        break;
                    }
                }
            }
            int slot=(int)kind;
            failures[slot]=Mathf.Min(10000,failures[slot]+1);
            string why = impossible ? "최소 이격 거리가 들판보다 큽니다" : !connected ? "들판 중앙의 NavMesh를 확인하세요" : "거리·장애물·연결 경로를 만족하는 지점이 없습니다";
            reasons[slot] = manual && !spawnEnabled ? why + " · 수동 생성 실패" : why + " · " + RetryDelay(kind) + "초 후 재탐색";
            if (failures[slot]==1) Debug.LogWarning("슬라임 생성 대기 · "+why,this);
            return false;
        }

        bool ClearOfSlimes(Vector3 point,SlimeKind kind)
        {
            float radius = kind==SlimeKind.Splitter ? .76f : .5f;
            foreach (var a in pool)
            {
                if (!a.Alive) continue;
                float gap=a.HitRadius+radius+.25f;
                if ((a.transform.position-point).sqrMagnitude<gap*gap) return false;
            }
            return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool DebugReady => repeatTest && repeating && Running && Player;
        public string DebugSpawn(bool split)
        {
            if (!DebugReady) return "반복 모드로 들판에 먼저 입장하세요";
            if (!split && PendingFragments>0) return "분열체가 기본 슬롯을 기다립니다";
            if (Count(split)>=(split?SplitCap:BasicCap)) return "생존 수 상한에 도달했습니다";
            if (split && !HasSplitReservation(Count(true))) return "분열체 예약 공간이 부족합니다";
            var kind=split?SlimeKind.Splitter:SlimeKind.Basic;
            return Birth(kind,Vector3.zero,true) ? "한 마리 생성했습니다" : reasons[(int)kind];
        }

        public void DebugClear()
        {
            if (!DebugReady) return;
            PopulationReset?.Invoke();
            foreach (var a in pool) if (a.Alive) a.Despawn();
            fragments.Clear();
            Array.Clear(failures,0,failures.Length); Array.Clear(reasons,0,reasons.Length);
            splitWasBlocked=false;
            ResetTimers();
            nextBirth=nextFragment=Time.time;
        }

        public void DebugReset()
        {
            if (!DebugReady) return;
            Begin(Player);
            basicDebt=initialBasic; splitterDebt=initialSplitters;
            nextBasic=nextSplitter=Time.time;
        }
#endif
    }
}
