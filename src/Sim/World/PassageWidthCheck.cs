using System;
using System.Collections.Generic;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Pravidlo C (CLAUDE.md, sekce Pohyb): najde na mapě průchody užší než
    /// <see cref="Data.MovementRules.MinPassageWidth"/> dlaždic a ohlásí je
    /// jako varování s pozicí místa.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Princip – pokrytí čtverci:</b> dlaždice je „dost široká“, když leží
    /// v nějakém CELÉM průchozím čtverci N × N (N = minimální šířka). Skupina
    /// jednotek široká N tudy projde. Ostatní průchozí dlaždice jsou „úzké“.
    /// Funguje to pro průchody v libovolném směru – i šikmé „schody“ mezi
    /// skalami, kde by jednoduchá kontrola „vlevo i vpravo skála“ selhala.
    /// </para>
    /// <para>
    /// <b>Průchod, ne výklenek:</b> úzké dlaždice se spojí do souvislých
    /// skupin (4-sousedství – stejná souvislost jako pohyb bez řezání rohů).
    /// Skupina je PRŮCHOD, když sousedí s širokým terénem na dvou či více
    /// oddělených místech – vede odněkud někam. Slepý výklenek ve skále
    /// (široký terén jen u vstupu) je neškodný a varování nedostane.
    /// Místa dotyku se oddělují podle 8-sousedství mezi sebou.
    /// </para>
    /// <para>
    /// <b>Rychlé pokrytí:</b> zda je čtverec celý průchozí, říká 2D prefixový
    /// součet neprůchozích dlaždic (O(1) na čtverec). Označení všech dlaždic
    /// všech průchozích čtverců dělá 2D rozdílové pole („difference array“):
    /// do rohů čtverce se zapíše +1/−1 a prefixový součet pak dá u každé
    /// dlaždice počet čtverců, které ji pokrývají. Celé je to O(šířka × výška)
    /// nezávisle na N.
    /// </para>
    /// <para>
    /// <b>Ložiska:</b> jako překážka se počítají jen TRVALÁ ložiska
    /// (<see cref="Data.DepositTypeDef.IsPermanent"/>, v prototypu 3×3), protože
    /// zůstanou i po vytěžení. Ložiska 1×1 (stromy, keře) zmizí – les smí
    /// záměrně tvořit úzký průchod (CLAUDE.md, „Pravidlo C a ložiska“).
    /// </para>
    /// <para>
    /// VÝKON: závisí na velikosti mapy – několik průchodů polem dlaždic
    /// (1024 × 1024 ≈ 1 M dlaždic, desítky ms). Běží jednou při načtení mapy,
    /// ne v simulaci.
    /// </para>
    /// </remarks>
    public static class PassageWidthCheck
    {
        /// <summary>Posuny 4 sousedů (x, y).</summary>
        private static readonly int[] Dx4 = { 1, -1, 0, 0 };

        private static readonly int[] Dy4 = { 0, 0, 1, -1 };

        /// <summary>
        /// Najde úzké průchody pro způsob pohybu a šířku z pravidel mapy.
        /// </summary>
        /// <returns>Varování seřazená podle pozice (řádky, pak sloupce) – vždy ve stejném pořadí.</returns>
        public static IReadOnlyList<MapWarning> Find(Map map)
        {
            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            return Find(map, map.Movement.PassageMovementIndex, map.Movement.MinPassageWidth);
        }

        /// <summary>
        /// Najde průchody užší než <paramref name="minWidth"/> pro způsob pohybu
        /// <paramref name="movementIndex"/>. Překážkou je neprůchozí terén
        /// a trvalá ložiska mapy.
        /// </summary>
        public static IReadOnlyList<MapWarning> Find(Map map, int movementIndex, int minWidth)
        {
            int width = map.Width;
            int height = map.Height;
            var passable = new bool[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    passable[(y * width) + x] = map.IsPassable(movementIndex, x, y);
                }
            }

            // Ložiska blokují jen způsoby pohybu s hledáním cesty (letci je přeletí).
            if (map.Movement.MovementTypes[movementIndex].UsesPathfinding)
            {
                foreach (MapDeposit deposit in map.Deposits)
                {
                    if (!deposit.Type.IsPermanent)
                    {
                        continue;
                    }

                    for (int y = deposit.Origin.Y; y < deposit.Origin.Y + deposit.Type.Height; y++)
                    {
                        for (int x = deposit.Origin.X; x < deposit.Origin.X + deposit.Type.Width; x++)
                        {
                            passable[(y * width) + x] = false;
                        }
                    }
                }
            }

            bool[] covered = ComputeCoverage(passable, width, height, minWidth);
            return FindNarrowPassages(map, passable, covered, movementIndex, minWidth);
        }

        /// <summary>
        /// Pro každou dlaždici: leží v nějakém celém průchozím čtverci
        /// <paramref name="size"/> × <paramref name="size"/>?
        /// </summary>
        private static bool[] ComputeCoverage(bool[] passable, int width, int height, int size)
        {
            // Prefixový součet neprůchozích: blocked[y, x] = počet neprůchozích
            // v obdélníku [0, x) × [0, y). Pole má rozměr (w + 1) × (h + 1).
            int stride = width + 1;
            var blocked = new int[stride * (height + 1)];
            for (int y = 0; y < height; y++)
            {
                int rowSum = 0;
                for (int x = 0; x < width; x++)
                {
                    rowSum += passable[(y * width) + x] ? 0 : 1;
                    blocked[((y + 1) * stride) + x + 1] = blocked[(y * stride) + x + 1] + rowSum;
                }
            }

            // Rozdílové pole: každý průchozí čtverec přičte 1 ke svým dlaždicím.
            var diff = new int[stride * (height + 1)];
            for (int y = 0; y + size <= height; y++)
            {
                for (int x = 0; x + size <= width; x++)
                {
                    int inside = blocked[((y + size) * stride) + x + size]
                        - blocked[(y * stride) + x + size]
                        - blocked[((y + size) * stride) + x]
                        + blocked[(y * stride) + x];
                    if (inside != 0)
                    {
                        continue;
                    }

                    diff[(y * stride) + x]++;
                    diff[(y * stride) + x + size]--;
                    diff[((y + size) * stride) + x]--;
                    diff[((y + size) * stride) + x + size]++;
                }
            }

            // Prefixový součet rozdílového pole = počet pokrývajících čtverců.
            var covered = new bool[width * height];
            var count = new int[stride * (height + 1)];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int value = diff[(y * stride) + x];
                    if (x > 0)
                    {
                        value += count[(y * stride) + x - 1];
                    }

                    if (y > 0)
                    {
                        value += count[((y - 1) * stride) + x];
                    }

                    if (x > 0 && y > 0)
                    {
                        value -= count[((y - 1) * stride) + x - 1];
                    }

                    count[(y * stride) + x] = value;
                    covered[(y * width) + x] = value > 0;
                }
            }

            return covered;
        }

        /// <summary>
        /// Sloučí úzké dlaždice do skupin a ohlásí ty, které jsou průchodem
        /// (dotýkají se širokého terénu na ≥ 2 oddělených místech).
        /// </summary>
        private static List<MapWarning> FindNarrowPassages(Map map, bool[] passable, bool[] covered, int movementIndex, int minWidth)
        {
            int width = map.Width;
            int height = map.Height;
            var warnings = new List<MapWarning>();

            // Číslo skupiny, ve které byla dlaždice zpracována (0 = zatím ne).
            // Stejné pole slouží i pro „místa dotyku“ – každá skupina má svá čísla,
            // takže se nemusí mazat.
            var componentOf = new int[width * height];
            var contactMark = new int[width * height];
            var component = new List<int>();
            var contacts = new List<int>();
            var queue = new Queue<int>();
            int componentId = 0;

            // DETERMINISMUS (a stabilní výpis): dlaždice po řádcích.
            for (int start = 0; start < passable.Length; start++)
            {
                if (!passable[start] || covered[start] || componentOf[start] != 0)
                {
                    continue;
                }

                componentId++;
                component.Clear();
                contacts.Clear();
                componentOf[start] = componentId;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int tile = queue.Dequeue();
                    component.Add(tile);
                    int tx = tile % width;
                    int ty = tile / width;
                    for (int d = 0; d < Dx4.Length; d++)
                    {
                        int nx = tx + Dx4[d];
                        int ny = ty + Dy4[d];
                        if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                        {
                            continue;
                        }

                        int neighbour = (ny * width) + nx;
                        if (!passable[neighbour])
                        {
                            continue;
                        }

                        if (covered[neighbour])
                        {
                            if (contactMark[neighbour] != componentId)
                            {
                                contactMark[neighbour] = componentId;
                                contacts.Add(neighbour);
                            }
                        }
                        else if (componentOf[neighbour] == 0)
                        {
                            componentOf[neighbour] = componentId;
                            queue.Enqueue(neighbour);
                        }
                    }
                }

                if (CountContactGroups(contacts, contactMark, componentId, width, height) >= 2)
                {
                    warnings.Add(CreateWarning(map, component, movementIndex, minWidth));
                }
            }

            return warnings;
        }

        /// <summary>
        /// Kolik oddělených míst dotyku má skupina: místa dotyku se spojují
        /// přes 8-sousedství (jen mezi sebou).
        /// </summary>
        private static int CountContactGroups(List<int> contacts, int[] contactMark, int componentId, int width, int height)
        {
            // Navštívená místa dotyku se přeznačí na záporné číslo skupiny.
            int visited = -componentId;
            int groups = 0;
            var stack = new Stack<int>();
            foreach (int first in contacts)
            {
                if (contactMark[first] == visited)
                {
                    continue;
                }

                groups++;
                contactMark[first] = visited;
                stack.Push(first);
                while (stack.Count > 0)
                {
                    int tile = stack.Pop();
                    int tx = tile % width;
                    int ty = tile / width;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = tx + dx;
                            int ny = ty + dy;
                            if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                            {
                                continue;
                            }

                            int neighbour = (ny * width) + nx;
                            if (contactMark[neighbour] == componentId)
                            {
                                contactMark[neighbour] = visited;
                                stack.Push(neighbour);
                            }
                        }
                    }
                }
            }

            return groups;
        }

        /// <summary>
        /// Varování pro skupinu úzkých dlaždic. Pozice = dlaždice skupiny
        /// nejblíž středu jejího ohraničujícího obdélníku (u rovné chodby
        /// její prostředek); při shodě první po řádcích.
        /// </summary>
        private static MapWarning CreateWarning(Map map, List<int> component, int movementIndex, int minWidth)
        {
            int width = map.Width;
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;
            foreach (int tile in component)
            {
                minX = Math.Min(minX, tile % width);
                maxX = Math.Max(maxX, tile % width);
                minY = Math.Min(minY, tile / width);
                maxY = Math.Max(maxY, tile / width);
            }

            // Dvojnásobné souřadnice, aby střed obdélníku byl celé číslo.
            int centerX2 = minX + maxX;
            int centerY2 = minY + maxY;
            int best = -1;
            long bestDistance = long.MaxValue;
            foreach (int tile in component)
            {
                long dx = (2L * (tile % width)) - centerX2;
                long dy = (2L * (tile / width)) - centerY2;
                long distance = (dx * dx) + (dy * dy);
                if (distance < bestDistance || (distance == bestDistance && tile < best))
                {
                    best = tile;
                    bestDistance = distance;
                }
            }

            var at = new TileCoord(best % width, best / width);
            string message = "Úzký průchod pro \"" + map.Movement.MovementTypes[movementIndex].Id + "\" (užší než "
                + minWidth + " dlaždice) u " + at + ": " + component.Count + " dlaždic v oblasti ["
                + minX + "; " + minY + "] – [" + maxX + "; " + maxY + "].";
            return new MapWarning(at, message);
        }
    }
}
