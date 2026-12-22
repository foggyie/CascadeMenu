using System;
using System.Collections.Generic;
using System.Reflection;
using GorillaNetworking;
using UnityEngine;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Util;
using NonsenseMenu.Mods.Overlays;
using NonsenseMenu.Mods.Player;
using NonsenseMenu.Mods.Tools;
using NonsenseMenu.Mods.Cosmetics;
using NonsenseMenu.Mods.Visual;
using NonsenseMenu.Mods.Movement;

namespace NonsenseMenu.Mods.Snake
{
    /// <summary>
    /// Grid AI adapted from the standalone Snake plugin: it plans a safe BFS
    /// path to the pellet, verifies the whole path keeps the tail reachable,
    /// and falls back to the move that leaves the most open space.
    /// 
    /// OPTIMIZATIONS:
    /// - Cached grid state to avoid redundant calculations
    /// - Early exit conditions in pathfinding
    /// - Reusable collections to reduce GC pressure
    /// </summary>
    internal sealed class SnakeBrain
    {
        private static readonly Vector2Int[] Dirs =
        {
            Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right
        };

        private int _columns = 42;
        private float _desperationSeconds = 15f;

        private Vector2Int _lastHead = new Vector2Int(int.MinValue, int.MinValue);
        private Vector2Int _planned;
        private int _lastScore = -1;
        private float _survivalStart = -1f;

        // Reusable collections to reduce GC
        private readonly HashSet<Vector2Int> _blockedCache = new HashSet<Vector2Int>();
        private int _lastWallCount = -1;
        private readonly HashSet<Vector2Int> _seenCache = new HashSet<Vector2Int>();
        private readonly Queue<Vector2Int> _queueCache = new Queue<Vector2Int>();
        private readonly Dictionary<Vector2Int, Vector2Int> _previousCache = new Dictionary<Vector2Int, Vector2Int>();
        private readonly List<Vector2Int> _pathCache = new List<Vector2Int>();
        private readonly Stack<Vector2Int> _stackCache = new Stack<Vector2Int>();

        internal float DesperationSeconds
        {
            get { return _desperationSeconds; }
            set { _desperationSeconds = Mathf.Max(1f, value); }
        }

        internal void Reset()
        {
            _lastHead = new Vector2Int(int.MinValue, int.MinValue);
            _planned = Vector2Int.zero;
            _lastScore = -1;
            _survivalStart = -1f;
            
            // Clear caches
            _blockedCache.Clear();
            _seenCache.Clear();
            _queueCache.Clear();
            _previousCache.Clear();
            _pathCache.Clear();
            _stackCache.Clear();
        }

        internal void Steer(GorillaComputer computer, List<Vector2Int> body, int rows)
        {
            if (computer == null || body == null || body.Count == 0) return;

            _columns = SnakeGame.Columns;
            if (rows <= 0) rows = 20;

            int score = SnakeGame.ReadScore();
            if (score != _lastScore)
            {
                _survivalStart = -1f;
                _lastScore = score;
            }

            Vector2Int head = body[0];
            Vector2Int pellet = SnakeGame.ReadPellet();
            Vector2Int currentDir = SnakeGame.ReadDirection();
            Vector2Int lastDir = SnakeGame.ReadLastDirection();
            HashSet<Vector2Int> walls = SnakeGame.ReadWalls();
            int wallCount = walls != null ? walls.Count : 0;
            _walls = walls;

            // Only recalculate if head moved (or a new wall appeared)
            if (head != _lastHead || wallCount != _lastWallCount)
            {
                _lastWallCount = wallCount;
                _lastHead = head;
                _planned = Choose(body, pellet, lastDir, rows);
            }

            if (_planned != Vector2Int.zero && _planned != currentDir)
            {
                SnakeGame.Turn(_planned);
            }
        }

        private Vector2Int Choose(List<Vector2Int> body, Vector2Int pellet, Vector2Int lastDir, int rows)
        {
            List<Vector2Int> path = BfsPath(body, pellet, lastDir, rows);

            if (path != null && path.Count > 0 && IsPathSafe(body, path, pellet, rows))
            {
                _survivalStart = -1f;
                return FirstStep(body[0], path[0], lastDir);
            }

            if (_survivalStart < 0f) _survivalStart = Time.time;
            if (path != null && path.Count > 0 && Time.time - _survivalStart > _desperationSeconds)
            {
                _survivalStart = -1f;
                Vector2Int risky = FirstStep(body[0], path[0], lastDir);
                if (risky != Vector2Int.zero) return risky;
            }

            return Survival(body, pellet, lastDir, rows);
        }

        // Hard mode walls (new in the game update), refreshed each Steer.
        private HashSet<Vector2Int> _walls;

        /// <summary>Outside the board or inside a hard-mode wall.</summary>
        private bool Off(Vector2Int cell, int rows)
        {
            if (cell.x < 0 || cell.x >= _columns || cell.y < 0 || cell.y >= rows) return true;
            return _walls != null && _walls.Count > 0 && _walls.Contains(cell);
        }

        private static Vector2Int FirstStep(Vector2Int head, Vector2Int first, Vector2Int lastDir)
        {
            Vector2Int delta = first - head;
            if (lastDir != Vector2Int.zero && delta == -lastDir) return Vector2Int.zero;
            return delta;
        }

        private List<Vector2Int> BfsPath(List<Vector2Int> body, Vector2Int pellet, Vector2Int lastDir, int rows)
        {
            Vector2Int head = body[0];
            if (pellet == head) 
            {
                _pathCache.Clear();
                return _pathCache;
            }

            // Reuse collections
            _blockedCache.Clear();
            _previousCache.Clear();
            _seenCache.Clear();
            _queueCache.Clear();

            // Build blocked set (exclude tail as it will move)
            for (int i = 0; i < body.Count - 1; i++) 
                _blockedCache.Add(body[i]);

            Vector2Int reverse = -lastDir;
            _seenCache.Add(head);
            _queueCache.Enqueue(head);
            bool found = false;

            while (_queueCache.Count > 0)
            {
                Vector2Int current = _queueCache.Dequeue();
                if (current == pellet)
                {
                    found = true;
                    break;
                }

                for (int i = 0; i < Dirs.Length; i++)
                {
                    Vector2Int direction = Dirs[i];
                    
                    // Skip reverse direction from head
                    if (current == head && lastDir != Vector2Int.zero && direction == reverse) 
                        continue;

                    Vector2Int next = current + direction;
                    
                    // Bounds check
                    if (Off(next, rows)) 
                        continue;
                    
                    // Skip if already seen or blocked
                    if (_seenCache.Contains(next) || _blockedCache.Contains(next)) 
                        continue;

                    _seenCache.Add(next);
                    _previousCache[next] = current;
                    _queueCache.Enqueue(next);
                }
            }

            if (!found) return null;

            // Reconstruct path
            _pathCache.Clear();
            Vector2Int node = pellet;
            while (node != head)
            {
                _pathCache.Add(node);
                node = _previousCache[node];
            }
            _pathCache.Reverse();
            return _pathCache;
        }

        private bool IsPathSafe(List<Vector2Int> body, List<Vector2Int> path, Vector2Int pellet, int rows)
        {
            var virtualBody = new List<Vector2Int>(body);
            for (int i = 0; i < path.Count; i++)
            {
                Vector2Int direction = path[i] - virtualBody[0];
                virtualBody = StepBody(virtualBody, direction, pellet);
                if (IsCollision(virtualBody, rows)) return false;
            }

            var obstacles = new HashSet<Vector2Int>();
            for (int i = 0; i < virtualBody.Count - 1; i++) obstacles.Add(virtualBody[i]);
            return CanReach(virtualBody[0], virtualBody[virtualBody.Count - 1], obstacles, rows);
        }

        private static List<Vector2Int> StepBody(List<Vector2Int> body, Vector2Int direction, Vector2Int pellet)
        {
            Vector2Int newHead = body[0] + direction;
            var result = new List<Vector2Int>(body.Count + 1) { newHead };
            bool eats = newHead == pellet;
            int keep = eats ? body.Count : body.Count - 1;
            for (int i = 0; i < keep; i++) result.Add(body[i]);
            return result;
        }

        private bool IsCollision(List<Vector2Int> body, int rows)
        {
            Vector2Int head = body[0];
            if (Off(head, rows)) return true;
            for (int i = 1; i < body.Count; i++)
            {
                if (body[i] == head) return true;
            }
            return false;
        }

        private Vector2Int Survival(List<Vector2Int> body, Vector2Int pellet, Vector2Int lastDir, int rows)
        {
            Vector2Int head = body[0];
            Vector2Int reverse = -lastDir;
            Vector2Int best = Vector2Int.zero;
            int bestSpace = -1;
            bool bestReach = false;

            for (int i = 0; i < Dirs.Length; i++)
            {
                Vector2Int direction = Dirs[i];
                if (lastDir != Vector2Int.zero && direction == reverse) continue;

                Vector2Int next = head + direction;
                if (Off(next, rows)) continue;

                List<Vector2Int> post = StepBody(body, direction, pellet);
                if (IsCollision(post, rows)) continue;

                var obstacles = new HashSet<Vector2Int>();
                for (int j = 1; j < post.Count - 1; j++) obstacles.Add(post[j]);

                int space = FloodFill(next, obstacles, rows);
                bool reach = CanReach(next, post[post.Count - 1], obstacles, rows);

                bool better =
                    best == Vector2Int.zero ||
                    (reach && !bestReach) ||
                    (reach == bestReach && space > bestSpace);

                if (better)
                {
                    best = direction;
                    bestSpace = space;
                    bestReach = reach;
                }
            }

            return best;
        }

        private int FloodFill(Vector2Int start, HashSet<Vector2Int> obstacles, int rows)
        {
            if (Off(start, rows)) return 0;
            if (obstacles.Contains(start)) return 0;

            // Reuse stack cache
            _seenCache.Clear();
            _stackCache.Clear();
            
            _seenCache.Add(start);
            _stackCache.Push(start);

            while (_stackCache.Count > 0)
            {
                Vector2Int current = _stackCache.Pop();
                for (int i = 0; i < Dirs.Length; i++)
                {
                    Vector2Int next = current + Dirs[i];
                    if (Off(next, rows)) continue;
                    if (obstacles.Contains(next)) continue;
                    if (!_seenCache.Add(next)) continue;
                    _stackCache.Push(next);
                }
            }

            return _seenCache.Count;
        }

        private bool CanReach(Vector2Int start, Vector2Int goal, HashSet<Vector2Int> obstacles, int rows)
        {
            if (start == goal) return true;

            // Reuse queue cache  
            _seenCache.Clear();
            _queueCache.Clear();
            
            _seenCache.Add(start);
            _queueCache.Enqueue(start);

            while (_queueCache.Count > 0)
            {
                Vector2Int current = _queueCache.Dequeue();
                for (int i = 0; i < Dirs.Length; i++)
                {
                    Vector2Int next = current + Dirs[i];
                    if (Off(next, rows)) continue;
                    if (obstacles.Contains(next)) continue;
                    if (!_seenCache.Add(next)) continue;
                    if (next == goal) return true;
                    _queueCache.Enqueue(next);
                }
            }

            return false;
        }
    }
}
