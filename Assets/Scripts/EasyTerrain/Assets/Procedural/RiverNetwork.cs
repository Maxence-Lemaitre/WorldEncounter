using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;

namespace EasyTerrain.Procedural
{
    /// <summary>Résultat d'une requête sur le réseau : la rivière la plus proche d'un point.</summary>
    internal struct RiverHit
    {
        public float Distance;      // distance à l'axe (m)
        public float HalfWidth;     // demi-largeur de l'eau (m)
        public float Depth01;       // profondeur du lit (fraction de la hauteur du monde)
        public float Valley;        // largeur de la vallée aplanie (m)
        public float Level;         // niveau de l'eau (0..1)
        public float FlowX, FlowZ;  // direction du courant (unitaire)
        public float Speed;         // vitesse relative 0..1
    }

    /// <summary>Un étang : le point bas où un bassin versant important n'a pas d'issue.</summary>
    internal struct PondHit
    {
        public float X, Z, Radius, Level;
    }

    /// <summary>
    /// Réseau hydrographique déterministe d'un monde infini.
    ///
    /// 1. Une grille de nœuds (espacement ~220 m, position décalée au hasard) porte l'altitude du terrain.
    /// 2. Chaque nœud s'écoule vers son voisin le plus bas (plus forte pente). Sans voisin plus bas, c'est un point bas (étang).
    /// 3. Le débit = nombre de nœuds en amont (bassin versant), compté sur au plus MaxUpstream niveaux : la valeur ne dépend
    ///    que du monde, jamais du chunk. Une rivière commence où le bassin versant dépasse un seuil (une source).
    /// 4. Chaque tronçon nœud → nœud est un tracé à méandres. Le niveau de l'eau ne fait que descendre vers l'aval.
    /// La largeur et la profondeur croissent avec le débit.
    /// </summary>
    internal sealed class RiverNetwork
    {
        #region Données
        private const int MaxUpstream = 24;     // niveaux d'amont pris en compte pour le débit
        private const int Pieces = 14;         // segments par tronçon (tracé polyligne)
        private const int NodeCacheLimit = 400000;

        private sealed class Node
        {
            public int I, J;
            public float X, Z, E;               // position monde et altitude (0..1) du terrain nu
            public float D;                     // altitude de drainage : terrain lissé + pente générale vers la côte
            public bool Land;                   // terre ferme hors îles côtières

            public bool FlowReady;
            public int FlowI, FlowJ;
            public bool HasFlow;                // sinon : point bas

            public int Acc = -1;                // bassin versant (nombre de nœuds), -1 = pas calculé

            public bool PrepReady;
            public bool IsRiver, IsPond;
            public float[] Px, Pz, Lev, Wd, Fx, Fz, Spd; // tracé (Pieces + 1 points), demi-largeur par point, courant par segment
            public float Half, Valley, MinX, MaxX, MinZ, MaxZ;
            public float PondRadius, PondLevel;
        }

        private readonly WorldModel _m;
        private readonly float _spacing, _sea, _worldHeight;
        private readonly float _maxHalf, _baseHalf, _depth01, _valley, _meander;
        private readonly int _minAcc, _seed;
        private readonly ConcurrentDictionary<long, Node> _nodes = new ConcurrentDictionary<long, Node>();

        private static readonly int[] Di = { -1, 0, 1, -1, 1, -1, 0, 1 };
        private static readonly int[] Dj = { -1, -1, -1, 0, 0, 1, 1, 1 };

        // Nœuds de la fenêtre 7x7 autour de la case courante, gardés par thread : les points voisins la réutilisent.
        private sealed class WindowCache
        {
            public readonly List<Node> Nodes = new List<Node>(64);
            public RiverNetwork Owner;
            public int I, J;
        }
        [ThreadStatic] private static WindowCache _cache;
        #endregion

        public RiverNetwork(WorldModel model, ProceduralWorldSettings s, int seed)
        {
            _m = model;
            _seed = seed;
            _spacing = Mathf.Max(80f, s.riverNodeSpacing);
            _sea = model.SeaLevel;
            _worldHeight = model.WorldHeight;
            _baseHalf = Mathf.Max(0f, s.riverWidth);
            _maxHalf = _baseHalf * 3.2f;
            _depth01 = Mathf.Max(0f, s.riverDepth) / Mathf.Max(1f, model.WorldHeight);
            _valley = Mathf.Max(10f, s.riverValley);
            _meander = Mathf.Clamp01(s.riverMeander);
            _minAcc = Mathf.Max(2, Mathf.RoundToInt(Mathf.Lerp(24f, 5f, Mathf.Clamp01(s.riverDensity))));
        }

        public bool Enabled => _baseHalf > 0f;

        #region Nœuds
        private static long Key(int i, int j) => ((long)i << 32) ^ (uint)j;

        private Node GetNode(int i, int j)
        {
            long key = Key(i, j);
            if (_nodes.TryGetValue(key, out Node n)) return n;
            if (_nodes.Count > NodeCacheLimit) _nodes.Clear();

            float x = (i + 0.2f + 0.6f * NoiseMath.Hash01(i, j, _seed + 1)) * _spacing;
            float z = (j + 0.2f + 0.6f * NoiseMath.Hash01(i, j, _seed + 2)) * _spacing;
            _m.SampleTerrainOnly(x, z, out float e, out float island, out float continent);
            // Altitude de drainage : moyenne sur une croix (gomme les petites bosses qui feraient des cuvettes)
            // plus une faible pente vers l'océan, pour que l'eau finisse par atteindre la côte.
            float r = _spacing * 1.1f, sum = e;
            for (int k = 0; k < 8; k++)
            {
                _m.SampleTerrainOnly(x + Di[k] * r, z + Dj[k] * r, out float ek, out float _);
                sum += ek;
            }
            float d = sum / 9f + continent * 0.02f;
            n = new Node { I = i, J = j, X = x, Z = z, E = e, D = d, Land = e > _sea + 0.006f && island < 0.02f };
            return _nodes.GetOrAdd(key, n);
        }

        /// <summary>Voisin le plus bas (plus forte pente). Les îles côtières ne reçoivent pas de rivière du continent.</summary>
        private void EnsureFlow(Node n)
        {
            if (n.FlowReady) return;
            lock (n)
            {
                if (n.FlowReady) return;
                float best = 0f; int bi = 0, bj = 0; bool found = false;
                for (int k = 0; k < 8; k++)
                {
                    Node t = GetNode(n.I + Di[k], n.J + Dj[k]);
                    float dx = t.X - n.X, dz = t.Z - n.Z;
                    float slope = (n.D - t.D) / Mathf.Sqrt(dx * dx + dz * dz);
                    if (slope > best && !(t.E > _sea && !t.Land)) { best = slope; bi = t.I; bj = t.J; found = true; }
                }
                n.HasFlow = found; n.FlowI = bi; n.FlowJ = bj;
                n.FlowReady = true;
            }
        }

        /// <summary>Bassin versant : nœuds en amont, sur au plus "depth" niveaux.</summary>
        private int Upstream(Node n, int depth)
        {
            int total = 1;
            if (depth <= 0) return total;
            for (int k = 0; k < 8; k++)
            {
                Node m = GetNode(n.I + Di[k], n.J + Dj[k]);
                if (!m.Land) continue;
                EnsureFlow(m);
                if (m.HasFlow && m.FlowI == n.I && m.FlowJ == n.J) total += Upstream(m, depth - 1);
            }
            return total;
        }

        private int Catchment(Node n)
        {
            int a = n.Acc;
            if (a >= 0) return a;
            a = Upstream(n, MaxUpstream);
            n.Acc = a;
            return a;
        }

        /// <summary>Prépare le tracé d'un nœud : méandres, niveau d'eau toujours décroissant, courant.</summary>
        private void EnsurePrepared(Node n)
        {
            if (n.PrepReady) return;
            lock (n)
            {
                if (n.PrepReady) return;
                n.IsRiver = false; n.IsPond = false;
                if (n.Land)
                {
                    EnsureFlow(n);
                    int acc = Catchment(n);
                    if (acc >= _minAcc)
                    {
                        n.Half = HalfFromAcc(acc);
                        n.Valley = _valley;
                        if (n.HasFlow) { BuildPath(n); n.IsRiver = true; }
                        else
                        {
                            // Point bas : la rivière se jette dans un étang (jamais de cours d'eau qui s'arrête dans le vide).
                            n.IsPond = true;
                            n.PondRadius = Mathf.Clamp(20f + 5f * Mathf.Sqrt(acc), 25f, _spacing * 0.4f);
                            n.PondLevel = Mathf.Max(n.E - _depth01 * 0.6f, _sea + 0.0004f);
                        }
                    }
                }
                n.PrepReady = true;
            }
        }

        /// <summary>Demi-largeur de l'eau pour un bassin versant donné : croît avec le débit, sur une large plage.</summary>
        private float HalfFromAcc(int acc)
        {
            float k = Mathf.Pow(acc / 40f, 0.5f);
            return Mathf.Clamp(_baseHalf * k, Mathf.Min(3.2f, _maxHalf), _maxHalf);
        }

        private static float S01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Affluent principal d'un nœud (le plus gros bassin versant qui s'y jette), ou null : le nœud est une source.</summary>
        private Node MainUpstream(Node n)
        {
            Node best = null; int bestAcc = _minAcc - 1;
            for (int k = 0; k < 8; k++)
            {
                Node m = GetNode(n.I + Di[k], n.J + Dj[k]);
                if (!m.Land) continue;
                EnsureFlow(m);
                if (!m.HasFlow || m.FlowI != n.I || m.FlowJ != n.J) continue;
                int a = Catchment(m);
                if (a > bestAcc) { bestAcc = a; best = m; }
            }
            return best;
        }

        /// <summary>
        /// Tangente du cours d'eau en un nœud : moyenne de la direction d'arrivée (depuis l'affluent principal) et de départ.
        /// Elle ne dépend que du nœud, donc deux tronçons voisins se raccordent sans cassure.
        /// </summary>
        private bool TangentOf(Node n, out float tx, out float tz)
        {
            tx = tz = 0f;
            if (!n.Land) return false;
            EnsureFlow(n);
            if (!n.HasFlow) return false;
            Node next = GetNode(n.FlowI, n.FlowJ);
            float ox = next.X - n.X, oz = next.Z - n.Z;
            float ol = Mathf.Max(1e-3f, Mathf.Sqrt(ox * ox + oz * oz));
            ox /= ol; oz /= ol;
            float ix = ox, iz = oz;
            Node up = MainUpstream(n);
            if (up != null)
            {
                ix = n.X - up.X; iz = n.Z - up.Z;
                float il = Mathf.Max(1e-3f, Mathf.Sqrt(ix * ix + iz * iz));
                ix /= il; iz /= il;
            }
            tx = ix + ox; tz = iz + oz;
            float tl = Mathf.Sqrt(tx * tx + tz * tz);
            if (tl < 1e-3f) { tx = ox; tz = oz; return true; }
            tx /= tl; tz /= tl;
            return true;
        }

        private void BuildPath(Node n)
        {
            Node t = GetNode(n.FlowI, n.FlowJ);

            // Embouchure : si l'aval n'est pas une terre, le tracé se prolonge jusqu'au rivage (pas de rivière qui s'arrête avant la mer).
            float ex = t.X, ez = t.Z;
            bool mouth = !t.Land;
            if (mouth)
            {
                float mx = t.X - n.X, mz = t.Z - n.Z, ml = Mathf.Max(1e-3f, Mathf.Sqrt(mx * mx + mz * mz));
                mx /= ml; mz /= ml;
                float maxExt = _spacing;
                for (float s = 0f; s <= maxExt; s += 10f)
                {
                    float qx = t.X + mx * s, qz = t.Z + mz * s;
                    _m.SampleTerrainOnly(qx, qz, out float qe, out float _);
                    ex = qx; ez = qz;
                    if (qe < _sea - 0.0015f) { ex = qx + mx * 15f; ez = qz + mz * 15f; break; }
                }
            }

            float dx = ex - n.X, dz = ez - n.Z;
            float len = Mathf.Max(1f, Mathf.Sqrt(dx * dx + dz * dz));
            float ux = dx / len, uz = dz / len;           // direction nœud -> aval
            float nx = -uz, nz = ux;                        // perpendiculaire

            // Tangentes (Hermite) : le cours d'eau reste lisse d'un tronçon à l'autre.
            if (!TangentOf(n, out float t0x, out float t0z)) { t0x = ux; t0z = uz; }
            float t1x = ux, t1z = uz;
            if (!mouth && TangentOf(t, out float a1x, out float a1z)) { t1x = a1x; t1z = a1z; }

            // Largeur : de celle du nœud à celle de l'aval. Une source démarre étroite, avec un petit bassin.
            bool head = MainUpstream(n) == null;
            float wN = head ? Mathf.Max(n.Half * 0.5f, 3f) : n.Half;
            float wT;
            if (mouth) wT = n.Half * 1.35f;
            else
            {
                EnsureFlow(t);
                int ta = Catchment(t);
                wT = ta >= _minAcc ? HalfFromAcc(ta) : n.Half;
            }

            int P = Pieces;
            n.Px = new float[P + 1]; n.Pz = new float[P + 1]; n.Lev = new float[P + 1]; n.Wd = new float[P + 1];
            n.Fx = new float[P]; n.Fz = new float[P]; n.Spd = new float[P];

            float amp = _meander * 0.34f * len;
            float sx = n.I * 3.7f + 11.3f, sz = n.J * 5.1f - 4.9f;
            float levelDrop = _depth01 * 0.6f;            // la surface est sous le terrain nu : chenal creusé
            float floor = _sea + 0.0004f;
            float lEnd = mouth ? floor : Mathf.Max(t.E - levelDrop, floor);
            float level = Mathf.Max(n.E - levelDrop, floor);

            n.MinX = n.MinZ = float.MaxValue; n.MaxX = n.MaxZ = float.MinValue;
            float maxW = 0f;
            for (int k = 0; k <= P; k++)
            {
                float u = (float)k / P;
                float u2 = u * u, u3 = u2 * u;
                float h00 = 2f * u3 - 3f * u2 + 1f, h10 = u3 - 2f * u2 + u, h01 = -2f * u3 + 3f * u2, h11 = u3 - u2;
                float bx = h00 * n.X + h10 * len * t0x + h01 * ex + h11 * len * t1x;
                float bz = h00 * n.Z + h10 * len * t0z + h01 * ez + h11 * len * t1z;
                // Méandre : enveloppe en sin² (dérivée nulle aux extrémités, donc raccord lisse avec les tronçons voisins).
                float sn = Mathf.Sin(Mathf.PI * u);
                float off = amp * sn * sn *
                            (NoiseMath.Perlin(u * 1.7f + sx, sz, _seed + 21) * 1.1f + 0.35f * NoiseMath.Perlin(u * 4.3f + sx, sz + 9f, _seed + 22));
                float px = bx + nx * off, pz = bz + nz * off;
                n.Px[k] = px; n.Pz[k] = pz;

                float w = Mathf.Lerp(wN, wT, S01(u)) * (1f + 0.2f * NoiseMath.Perlin(px / 160f + 3.1f, pz / 160f - 1.7f, _seed + 23));
                if (head) w *= 1f + 1.6f * (1f - S01(u / 0.25f));
                w = Mathf.Max(3f, w);
                n.Wd[k] = w; maxW = Mathf.Max(maxW, w);
                if (k == 0) n.Lev[0] = level;
                else if (k == P) n.Lev[P] = Mathf.Min(level, lEnd);
                else
                {
                    _m.SampleTerrainOnly(px, pz, out float e, out float _);
                    level = Mathf.Max(lEnd, Mathf.Min(level, e - levelDrop));   // ne remonte jamais
                    n.Lev[k] = level;
                }
                n.MinX = Mathf.Min(n.MinX, px); n.MaxX = Mathf.Max(n.MaxX, px);
                n.MinZ = Mathf.Min(n.MinZ, pz); n.MaxZ = Mathf.Max(n.MaxZ, pz);
            }
            n.Lev[P] = Mathf.Min(n.Lev[P], n.Lev[P - 1]);

            for (int k = 0; k < P; k++)
            {
                float sdx = n.Px[k + 1] - n.Px[k], sdz = n.Pz[k + 1] - n.Pz[k];
                float sl = Mathf.Max(1e-4f, Mathf.Sqrt(sdx * sdx + sdz * sdz));
                n.Fx[k] = sdx / sl; n.Fz[k] = sdz / sl;
                float slope = (n.Lev[k] - n.Lev[k + 1]) * _worldHeight / sl;          // m de chute par m
                n.Spd[k] = Mathf.Clamp(0.2f + slope * 9f, 0.2f, 1f);
            }
            float pad = maxW * 2.4f + n.Valley + 48f;
            n.MinX -= pad; n.MaxX += pad; n.MinZ -= pad; n.MaxZ += pad;
        }
        #endregion

        #region Requêtes
        private List<Node> WindowFor(float wx, float wz)
        {
            int ci = Mathf.FloorToInt(wx / _spacing), cj = Mathf.FloorToInt(wz / _spacing);
            WindowCache c = _cache;
            if (c == null) _cache = c = new WindowCache();
            if (c.Owner == this && c.I == ci && c.J == cj) return c.Nodes;

            List<Node> window = c.Nodes;
            window.Clear();
            for (int j = cj - 3; j <= cj + 3; j++)
                for (int i = ci - 3; i <= ci + 3; i++)
                {
                    Node n = GetNode(i, j);
                    EnsurePrepared(n);
                    if (n.IsRiver || n.IsPond) window.Add(n);
                }
            c.Owner = this; c.I = ci; c.J = cj;
            return window;
        }

        /// <summary>Rivière la plus proche (dans sa zone d'influence). Faux s'il n'y en a aucune.</summary>
        public bool QueryRiver(float wx, float wz, out RiverHit hit)
        {
            hit = default;
            List<Node> w = WindowFor(wx, wz);
            float best = float.MaxValue; bool found = false;
            for (int a = 0; a < w.Count; a++)
            {
                Node n = w[a];
                if (!n.IsRiver) continue;
                if (wx < n.MinX || wx > n.MaxX || wz < n.MinZ || wz > n.MaxZ) continue;
                for (int k = 0; k < Pieces; k++)
                {
                    float ax = n.Px[k], az = n.Pz[k];
                    float bx = n.Px[k + 1] - ax, bz = n.Pz[k + 1] - az;
                    float len2 = bx * bx + bz * bz;
                    float u = len2 > 1e-6f ? Mathf.Clamp01(((wx - ax) * bx + (wz - az) * bz) / len2) : 0f;
                    float cx = ax + bx * u - wx, cz = az + bz * u - wz;
                    float d2 = cx * cx + cz * cz;
                    if (d2 >= best) continue;
                    best = d2; found = true;
                    hit.Level = Mathf.Lerp(n.Lev[k], n.Lev[k + 1], u);
                    hit.FlowX = n.Fx[k]; hit.FlowZ = n.Fz[k]; hit.Speed = n.Spd[k];
                    hit.HalfWidth = Mathf.Lerp(n.Wd[k], n.Wd[k + 1], u); hit.Valley = n.Valley;
                }
            }
            if (!found) return false;
            hit.Distance = Mathf.Sqrt(best);
            hit.Depth01 = _depth01 * Mathf.Clamp(Mathf.Sqrt(hit.HalfWidth / Mathf.Max(0.1f, _baseHalf)), 0.6f, 1.6f);
            return true;
        }

        public bool QueryPond(float wx, float wz, out PondHit pond)
        {
            pond = default;
            List<Node> w = WindowFor(wx, wz);
            for (int a = 0; a < w.Count; a++)
            {
                Node n = w[a];
                if (!n.IsPond) continue;
                float dx = wx - n.X, dz = wz - n.Z, r = n.PondRadius * 2.1f;
                if (dx * dx + dz * dz > r * r) continue;
                pond.X = n.X; pond.Z = n.Z; pond.Radius = n.PondRadius; pond.Level = n.PondLevel;
                return true;
            }
            return false;
        }
        #endregion
    }
}
