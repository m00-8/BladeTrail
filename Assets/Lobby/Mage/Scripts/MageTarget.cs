using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Lobby.Mage
{
    // Something the mage's spells can hit: training dummies (MageTarget on a collider; the practice lab that placed them was removed). Keeps a hit count,
    // wobbles when struck and can slide side to side to practise moving shots.
    [DisallowMultipleComponent]
    public sealed class MageTarget : MonoBehaviour
    {
        public static readonly List<MageTarget> All = new List<MageTarget>();

        [Tooltip("Optional label above the dummy that shows the hit count.")]
        public TextMesh counter;
        [Tooltip("Side-to-side travel (m, along local X) and its period (s); 0 = stands still.")]
        public float slide, slidePeriod = 4f;

        Vector3 home;
        Quaternion rest;
        Vector3 wobbleAxis;
        float wobble, wobbleVel;
        int hits, damage;

        public int Hits => hits;
        public Vector3 Center
        {
            get
            {
                var c = GetComponent<Collider>();
                return c ? c.bounds.center : transform.position + Vector3.up;
            }
        }

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Start()
        {
            home = transform.position;
            rest = transform.rotation;
            Show();
        }

        public void Hit(int amount, Vector3 point, Vector3 direction)
        {
            hits++; damage += amount;
            var d = direction; d.y = 0;
            if (d.sqrMagnitude < 1e-4f) d = transform.forward;
            wobbleAxis = Vector3.Cross(Vector3.up, d.normalized);
            wobbleVel += 220f;
            Show();
        }

        void Show() { if (counter) counter.text = hits == 0 ? "" : "명중 " + hits + "   피해 " + damage; }

        void Update()
        {
            // Damped spring back to upright.
            wobbleVel += (-wobble * 90f - wobbleVel * 9f) * Time.deltaTime;
            wobble += wobbleVel * Time.deltaTime;
            var pos = home;
            if (slide > 0) pos = home + (rest * Vector3.right) * slide * Mathf.Sin(Time.time * Mathf.PI * 2 / Mathf.Max(.5f, slidePeriod));
            transform.SetPositionAndRotation(pos, Quaternion.AngleAxis(wobble, wobbleAxis.sqrMagnitude > 0 ? wobbleAxis : Vector3.right) * rest);
            if (counter) counter.transform.rotation = Camera.main ? Quaternion.LookRotation(counter.transform.position - Camera.main.transform.position) : counter.transform.rotation;
        }
    }
}
