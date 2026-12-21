using SaintCoinach.Schema.GameData;
using SaintCoinach.Schema.Layout;

namespace SaintCoinach.Schema.Migration;

/// <summary>Where each column of an old layout went in a new layout.</summary>
public sealed class ColumnMapping
{
    /// <summary>New column of each old column, or -1 when it has no counterpart (removed).</summary>
    public required int[] NewOf { get; init; }

    /// <summary>Share of sampled rows on which the two columns agree; null without data.</summary>
    public required double?[] Agreement { get; init; }

    /// <summary>How much the old column's values vary (0 = constant): an agreement on a constant column proves little.</summary>
    public required double[] Information { get; init; }

    /// <summary>Old columns matched out of order (by data alone).</summary>
    public required bool[] Moved { get; init; }

    public int RowsCompared { get; init; }

    /// <summary>
    /// Old columns whose nearest data-confirmed neighbours on both sides moved by the same amount:
    /// they sit inside a stretch that did not change, so even a constant column is placed safely.
    /// </summary>
    public required bool[] Anchored { get; init; }

    /// <summary>
    /// A new column nobody was matched to that fits an old column's data as well as its match
    /// (duplicated columns): the match is a guess between the two. -1 when there is none.
    /// </summary>
    public required int[] Alternative { get; init; }

    internal double RowWeight { get; init; } = 1;

    public int[] OldOf(int newColumnCount)
    {
        var result = Enumerable.Repeat(-1, newColumnCount).ToArray();
        for (var i = 0; i < NewOf.Length; i++)
            if (NewOf[i] >= 0)
                result[NewOf[i]] = i;
        return result;
    }

    /// <summary>
    /// How sure the match of an old column is: 1 for informative columns agreeing everywhere,
    /// lower when the data disagrees or proves little, 0.3 for type-only matches.
    /// </summary>
    public double Confidence(int oldColumn)
    {
        if (NewOf[oldColumn] < 0)
            return 0;
        if (Agreement[oldColumn] is not { } a)
            return 0.3;
        if (Alternative[oldColumn] >= 0)
            return Math.Min(0.5, DirectConfidence(oldColumn));
        var direct = DirectConfidence(oldColumn);
        return direct < 0.8 && a >= 0.95 && Anchored[oldColumn] ? 0.8 : direct;
    }

    internal double DirectConfidence(int oldColumn)
    {
        if (NewOf[oldColumn] < 0 || Agreement[oldColumn] is not { } a)
            return 0;
        var info = Math.Min(1, Information[oldColumn] * 4) * RowWeight;
        return Math.Clamp(a * (0.4 + 0.6 * info), 0, 1);
    }
}

/// <summary>
/// Aligns the columns of two layouts of one sheet. Columns keep their relative order between
/// patches (new ones are inserted, old ones removed), so the alignment is an order-preserving
/// one maximizing a per-pair score: type compatibility plus, when both sides have data, how
/// often the columns hold the same value on the same rows. Afterwards, leftover columns whose
/// data agrees almost perfectly are matched even out of order.
/// </summary>
public static class ColumnAligner
{
    private enum TypeClass
    {
        String,
        Bool,
        Integer,
        Float,
    }

    private static TypeClass Class(ColumnType t) =>
        t switch
        {
            ColumnType.String => TypeClass.String,
            ColumnType.Bool or >= ColumnType.PackedBool0 and <= ColumnType.PackedBool7 =>
                TypeClass.Bool,
            ColumnType.Float32 => TypeClass.Float,
            _ => TypeClass.Integer,
        };

    private const double SameTypeScore = 0.3;
    private const double CompatibleTypeScore = 0.15;
    private const int BandMargin = 128;
    private const double GapOpen = 0.2;

    /// <param name="oldCodes">Old data per column, rows aligned with <paramref name="newCodes"/>; null for none.</param>
    /// <param name="sameLanguage">
    /// False when the two samples are in different languages: strings are then compared only by
    /// whether they are empty.
    /// </param>
    public static ColumnMapping Align(
        SheetLayout oldLayout,
        SheetLayout newLayout,
        long[][]? oldCodes = null,
        long[][]? newCodes = null,
        bool sameLanguage = true
    )
    {
        if (!sameLanguage && oldCodes != null && newCodes != null)
        {
            oldCodes = EmptinessOnly(oldLayout, oldCodes);
            newCodes = EmptinessOnly(newLayout, newCodes);
        }
        var m = oldLayout.Columns.Count;
        var n = newLayout.Columns.Count;
        var rows =
            oldCodes != null
            && newCodes != null
            && oldCodes.Length == m
            && newCodes.Length == n
            && m > 0
            && n > 0
                ? Math.Min(oldCodes[0].Length, newCodes[0].Length)
                : 0;
        var hasData = rows > 0;
        var rowWeight = rows / (rows + 8.0);
        var oldInfo = hasData ? oldCodes!.Select(Information).ToArray() : new double[m];
        var newInfo = hasData ? newCodes!.Select(Information).ToArray() : new double[n];
        var oldTypes = oldLayout.Columns.Select(c => c.Type).ToArray();
        var newTypes = newLayout.Columns.Select(c => c.Type).ToArray();

        double Agreement(int i, int j)
        {
            var a = oldCodes![i];
            var b = newCodes![j];
            var isString = oldTypes[i] == ColumnType.String;
            double same = 0;
            for (var r = 0; r < rows; r++)
            {
                if (a[r] == b[r])
                    same++;
                else if (isString && a[r] != 0 && b[r] != 0)
                    same += 0.5; // both have text: different languages still agree on that
            }
            return same / rows;
        }

        double Score(int i, int j, out double agreement)
        {
            agreement = double.NaN;
            if (Class(oldTypes[i]) != Class(newTypes[j]))
                return double.NegativeInfinity;
            var score = oldTypes[i] == newTypes[j] ? SameTypeScore : CompatibleTypeScore;
            if (!hasData)
                return score;
            agreement = Agreement(i, j);
            // little data proves little: 2 rows count 0.2, 32 rows 0.8
            var weight =
                Math.Max(0.05, Math.Min(1, 4 * Math.Min(oldInfo[i], newInfo[j]))) * rowWeight;
            return score + 2 * weight * (2 * agreement - 1);
        }

        // Banded order-preserving alignment with affine gaps (Gotoh): opening a run of skipped
        // columns costs, extending it does not, so inserted or removed columns come out as a few
        // blocks rather than scattered single gaps where the data cannot tell columns apart.
        var dmin = Math.Min(0, n - m) - BandMargin;
        var dmax = Math.Max(0, n - m) + BandMargin;
        var width = dmax - dmin + 1;
        var size = (m + 1) * width;
        var match = new double[size]; // ends with old i-1 matched to new j-1
        var skipOld = new double[size]; // ends with old i-1 skipped
        var skipNew = new double[size]; // ends with new j-1 skipped
        var fromMatch = new byte[size];
        var fromSkipOld = new byte[size];
        var fromSkipNew = new byte[size];
        Array.Fill(match, double.NegativeInfinity);
        Array.Fill(skipOld, double.NegativeInfinity);
        Array.Fill(skipNew, double.NegativeInfinity);
        int Cell(int i, int j) =>
            j - i - dmin is var d && d >= 0 && d < width && j >= 0 && j <= n ? i * width + d : -1;
        match[Cell(0, 0)] = 0;

        // best of the three states at a cell, preferring skips on ties so that, with nothing
        // else to go on, inserted columns are placed at the end
        static (double Value, byte State) Best(
            double mv,
            double ov,
            double nv,
            double openOld,
            double openNew
        )
        {
            var (v, s) = (nv - openNew, (byte)3);
            if (ov - openOld > v)
                (v, s) = (ov - openOld, 2);
            if (mv > v)
                (v, s) = (mv, 1);
            return (v, s);
        }

        for (var i = 0; i <= m; i++)
        {
            var jFrom = Math.Max(0, i + dmin);
            var jTo = Math.Min(n, i + dmax);
            for (var j = jFrom; j <= jTo; j++)
            {
                if (i == 0 && j == 0)
                    continue;
                var c = Cell(i, j);
                if (i > 0 && j > 0 && Cell(i - 1, j - 1) is var p and >= 0)
                {
                    var (prev, state) = Best(match[p], skipOld[p], skipNew[p], 0, 0);
                    if (prev > double.NegativeInfinity)
                    {
                        var s = Score(i - 1, j - 1, out _);
                        if (s > 0)
                            (match[c], fromMatch[c]) = (prev + s, state);
                    }
                }
                if (i > 0 && Cell(i - 1, j) is var u and >= 0)
                {
                    // skipping old column i-1: open from match/skipNew, extend skipOld
                    var (v, state) = Best(
                        match[u] - GapOpen,
                        skipOld[u] + GapOpen,
                        skipNew[u],
                        GapOpen,
                        GapOpen
                    );
                    (skipOld[c], fromSkipOld[c]) = (v, state);
                }
                if (j > 0 && Cell(i, j - 1) is var l and >= 0)
                {
                    var (v, state) = Best(
                        match[l] - GapOpen,
                        skipOld[l],
                        skipNew[l] + GapOpen,
                        GapOpen,
                        GapOpen
                    );
                    (skipNew[c], fromSkipNew[c]) = (v, state);
                }
            }
        }

        var newOf = Enumerable.Repeat(-1, m).ToArray();
        var agreements = new double?[m];
        {
            int i = m,
                j = n;
            var end = Cell(m, n);
            var state = Best(match[end], skipOld[end], skipNew[end], 0, 0).State;
            while (i > 0 || j > 0)
            {
                var c = Cell(i, j);
                if (state == 1)
                {
                    state = fromMatch[c];
                    i--;
                    j--;
                    newOf[i] = j;
                }
                else if (state == 2)
                {
                    state = fromSkipOld[c];
                    i--;
                }
                else
                {
                    state = fromSkipNew[c];
                    j--;
                }
                if (state == 0)
                    break;
            }
        }

        var moved = new bool[m];
        if (hasData && rows >= 8)
        {
            // Columns that changed place: when old i and new j are each other's best match by a
            // clear margin, take that over the order-preserving result.
            var bestJ = Enumerable.Repeat(-1, m).ToArray();
            var bestA = new double[m];
            var secondA = new double[m];
            var bestI = Enumerable.Repeat(-1, n).ToArray();
            var bestIA = new double[n];
            for (var i = 0; i < m; i++)
            {
                if (oldInfo[i] < 0.1)
                    continue;
                for (var j = 0; j < n; j++)
                {
                    if (newInfo[j] < 0.1 || Class(oldTypes[i]) != Class(newTypes[j]))
                        continue;
                    var ag = Agreement(i, j);
                    if (ag > bestA[i])
                        (secondA[i], bestA[i], bestJ[i]) = (bestA[i], ag, j);
                    else if (ag > secondA[i])
                        secondA[i] = ag;
                    if (ag > bestIA[j])
                        (bestIA[j], bestI[j]) = (ag, i);
                }
            }
            var holder = Enumerable.Repeat(-1, n).ToArray();
            for (var i = 0; i < m; i++)
                if (newOf[i] >= 0)
                    holder[newOf[i]] = i;
            for (var i = 0; i < m; i++)
            {
                var j = bestJ[i];
                if (
                    j < 0
                    || j == newOf[i]
                    || bestI[j] != i
                    || bestA[i] < 0.9
                    || bestA[i] - secondA[i] < 0.03
                )
                    continue;
                if (newOf[i] >= 0 && bestA[i] < Agreement(i, newOf[i]) + 0.03)
                    continue;
                if (holder[j] >= 0)
                    newOf[holder[j]] = -1;
                if (newOf[i] >= 0)
                    holder[newOf[i]] = -1;
                newOf[i] = j;
                holder[j] = i;
                moved[i] = true;
            }
        }
        // Fill gaps by position: a run of unmatched old columns between two matches with the same
        // shift, facing a run of free new columns of the same length and compatible types, is the
        // same columns whose values changed (ids renumbered by the patch, for example).
        {
            var held = new bool[n];
            foreach (var j in newOf)
                if (j >= 0)
                    held[j] = true;
            for (var a = 0; a < m; )
            {
                if (newOf[a] >= 0)
                {
                    a++;
                    continue;
                }
                var b = a;
                while (b + 1 < m && newOf[b + 1] < 0)
                    b++;
                int? shiftBefore = a > 0 ? newOf[a - 1] - (a - 1) : null;
                int? shiftAfter = b + 1 < m ? newOf[b + 1] - (b + 1) : null;
                var shift = shiftBefore ?? shiftAfter;
                if (
                    shift != null
                    && (shiftBefore == null || shiftAfter == null || shiftBefore == shiftAfter)
                    && a + shift >= 0
                    && b + shift < n
                    && Enumerable
                        .Range(a, b - a + 1)
                        .All(i =>
                            !held[i + shift.Value]
                            && Class(oldTypes[i]) == Class(newTypes[i + shift.Value])
                        )
                )
                {
                    for (var i = a; i <= b; i++)
                    {
                        newOf[i] = i + shift.Value;
                        held[i + shift.Value] = true;
                    }
                }
                a = b + 1;
            }
        }

        // leftovers: match out of order when the data leaves no doubt
        if (hasData)
        {
            var taken = new HashSet<int>(newOf.Where(j => j >= 0));
            for (var i = 0; i < m; i++)
            {
                if (newOf[i] >= 0 || oldInfo[i] < 0.1)
                    continue;
                int bestJ = -1;
                double bestA = 0.9;
                for (var j = 0; j < n; j++)
                {
                    if (
                        taken.Contains(j)
                        || Class(oldTypes[i]) != Class(newTypes[j])
                        || newInfo[j] < 0.1
                    )
                        continue;
                    var a = Agreement(i, j);
                    if (a > bestA)
                        (bestJ, bestA) = (j, a);
                }
                if (bestJ >= 0)
                {
                    newOf[i] = bestJ;
                    moved[i] = true;
                    taken.Add(bestJ);
                }
            }
            for (var i = 0; i < m; i++)
                if (newOf[i] >= 0)
                    agreements[i] = Agreement(i, newOf[i]);
        }

        var mapping = new ColumnMapping
        {
            NewOf = newOf,
            Agreement = agreements,
            Information = oldInfo,
            Moved = moved,
            RowsCompared = rows,
            RowWeight = hasData ? rowWeight : 0,
            Anchored = new bool[m],
            Alternative = Enumerable.Repeat(-1, m).ToArray(),
        };
        if (hasData)
        {
            var free = new bool[n];
            Array.Fill(free, true);
            foreach (var j in newOf)
                if (j >= 0)
                    free[j] = false;
            for (var i = 0; i < m; i++)
            {
                if (newOf[i] < 0)
                    continue;
                var a = agreements[i]!.Value;
                for (var j = Math.Max(0, newOf[i] - 8); j <= Math.Min(n - 1, newOf[i] + 8); j++)
                {
                    if (
                        free[j]
                        && Class(oldTypes[i]) == Class(newTypes[j])
                        && Agreement(i, j) >= a - 0.02
                    )
                    {
                        mapping.Alternative[i] = j;
                        break;
                    }
                }
            }

            // nearest confirmed neighbour shift on each side
            var confirmed = Enumerable
                .Range(0, m)
                .Select(i => newOf[i] >= 0 && !moved[i] && mapping.DirectConfidence(i) >= 0.8)
                .ToArray();
            var before = new int?[m];
            int? last = null;
            for (var i = 0; i < m; i++)
            {
                before[i] = last;
                if (confirmed[i])
                    last = newOf[i] - i;
            }
            last = null;
            for (var i = m - 1; i >= 0; i--)
            {
                if (newOf[i] >= 0 && !moved[i])
                {
                    var shift = newOf[i] - i;
                    // the sheet's ends count as anchors too: shift 0 at the start, n - m at the end
                    mapping.Anchored[i] = (before[i] ?? 0) == shift && (last ?? n - m) == shift;
                }
                if (confirmed[i])
                    last = newOf[i] - i;
            }
        }
        return mapping;
    }

    private static long[][] EmptinessOnly(SheetLayout layout, long[][] codes) =>
        codes
            .Select(
                (col, c) =>
                    layout.Columns[c].Type == ColumnType.String
                        ? col.Select(v => v == 0 ? 0L : 1L).ToArray()
                        : col
            )
            .ToArray();

    /// <summary>1 − share of the most common value: 0 for a constant column.</summary>
    private static double Information(long[] codes)
    {
        if (codes.Length == 0)
            return 0;
        var counts = new Dictionary<long, int>();
        var max = 0;
        foreach (var c in codes)
        {
            counts.TryGetValue(c, out var k);
            counts[c] = ++k;
            if (k > max)
                max = k;
        }
        return 1 - max / (double)codes.Length;
    }
}
