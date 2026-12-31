using System.Globalization;
using System.Text;

namespace PersonalOfficeSuite.Excel;

public enum ExcelValueKind
{
    Blank,
    Number,
    Text,
    Boolean,
    Error
}

public readonly record struct ExcelValue
{
    private ExcelValue(ExcelValueKind kind, double number, string? text, bool boolean)
    {
        Kind = kind;
        Number = number;
        Text = text;
        Boolean = boolean;
    }

    public ExcelValueKind Kind { get; }
    public double Number { get; }
    public string? Text { get; }
    public bool Boolean { get; }

    public static ExcelValue Blank => new(ExcelValueKind.Blank, 0, null, false);
    public static ExcelValue FromNumber(double value) =>
        double.IsFinite(value)
            ? new(ExcelValueKind.Number, value, null, false)
            : Error("#NUM!");
    public static ExcelValue FromText(string value) => new(ExcelValueKind.Text, 0, value, false);
    public static ExcelValue FromBoolean(bool value) => new(ExcelValueKind.Boolean, 0, null, value);
    public static ExcelValue Error(string code) => new(ExcelValueKind.Error, 0, code, false);

    public bool IsError => Kind == ExcelValueKind.Error;
    public string ErrorCode => IsError ? Text ?? "#VALUE!" : string.Empty;

    public string ToInvariantString() => Kind switch
    {
        ExcelValueKind.Blank => string.Empty,
        ExcelValueKind.Number => Number.ToString("G17", CultureInfo.InvariantCulture),
        ExcelValueKind.Text => Text ?? string.Empty,
        ExcelValueKind.Boolean => Boolean ? "TRUE" : "FALSE",
        ExcelValueKind.Error => ErrorCode,
        _ => string.Empty
    };
}

public sealed record ExcelCalculationResult(
    IReadOnlyDictionary<string, ExcelValue> Values,
    IReadOnlyDictionary<string, IReadOnlySet<string>> Dependencies,
    IReadOnlyList<string> CircularReferences,
    IReadOnlyList<string> EvaluationOrder);

/// <summary>
/// Deterministic, resource-bounded formula calculation kernel for the Personal Office Suite.
/// This first compatibility profile deliberately implements only the documented subset of
/// SpreadsheetML expression and function semantics; unsupported functions return #NAME?
/// and resource-limit violations are rejected rather than silently approximated.
/// </summary>
public sealed class ExcelFormulaEngine
{
    private const int MaximumFormulaLength = 8192;
    private const int MaximumRangeCells = 100_000;
    private const int MaximumNestingDepth = 128;
    private const int MaximumFunctionNestingDepth = 64;
    private const int MaximumFunctionArguments = 255;

    public ExcelValue Calculate(
        string formula,
        Func<string, ExcelValue> cellResolver)
    {
        ArgumentNullException.ThrowIfNull(cellResolver);
        var parsed = Parse(formula);
        var context = new EvaluationContext(cellResolver, ResolveRange);
        return parsed.Expression.Evaluate(context).AsScalar();
    }

    public IReadOnlySet<string> GetDependencies(string formula) =>
        Parse(formula).Dependencies;

    public ExcelCalculationResult CalculateWorkbook(
        IReadOnlyDictionary<string, ExcelValue> literalCells,
        IReadOnlyDictionary<string, string> formulas)
    {
        ArgumentNullException.ThrowIfNull(literalCells);
        ArgumentNullException.ThrowIfNull(formulas);

        var values = new Dictionary<string, ExcelValue>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in literalCells)
        {
            var cell = NormalizeCellReference(pair.Key);
            values[cell] = pair.Value;
        }

        var formulaMap = new Dictionary<string, ParsedFormula>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in formulas)
        {
            var cell = NormalizeCellReference(pair.Key);
            formulaMap[cell] = Parse(pair.Value);
        }

        var dependencies = formulaMap.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlySet<string>)new HashSet<string>(pair.Value.Dependencies, StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

        var state = new Dictionary<string, VisitState>(StringComparer.OrdinalIgnoreCase);
        var stack = new List<string>();
        var circular = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();

        ExcelValue ResolveCell(string cellReference)
        {
            var normalized = NormalizeCellReference(cellReference);
            if (state.TryGetValue(normalized, out var visitState))
            {
                if (visitState == VisitState.Visiting)
                {
                    var start = stack.FindIndex(item => string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase));
                    foreach (var item in stack.Skip(Math.Max(0, start)))
                    {
                        circular.Add(item);
                    }

                    circular.Add(normalized);
                    return ExcelValue.Error("#VALUE!");
                }

                if (visitState == VisitState.Complete && values.TryGetValue(normalized, out var completed))
                {
                    return completed;
                }
            }

            if (!formulaMap.TryGetValue(normalized, out var parsed))
            {
                return values.TryGetValue(normalized, out var literal)
                    ? literal
                    : ExcelValue.Blank;
            }

            // Avoid unbounded recursive evaluation on adversarial dependency chains.
            if (stack.Count >= MaximumNestingDepth)
            {
                return ExcelValue.Error("#VALUE!");
            }

            state[normalized] = VisitState.Visiting;
            stack.Add(normalized);

            ExcelValue result;
            try
            {
                result = parsed.Expression.Evaluate(
                    new EvaluationContext(ResolveCell, ResolveRange)).AsScalar();
                if (circular.Contains(normalized))
                {
                    result = ExcelValue.Error("#VALUE!");
                }
            }
            catch (FormulaParseException)
            {
                result = ExcelValue.Error("#VALUE!");
            }
            finally
            {
                stack.RemoveAt(stack.Count - 1);
            }

            values[normalized] = result;
            state[normalized] = VisitState.Complete;
            order.Add(normalized);
            return result;
        }

        foreach (var key in formulaMap.Keys.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
        {
            _ = ResolveCell(key);
        }

        return new ExcelCalculationResult(
            new Dictionary<string, ExcelValue>(values, StringComparer.OrdinalIgnoreCase),
            dependencies,
            circular.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray(),
            order.ToArray());
    }

    private static ParsedFormula Parse(string formula)
    {
        if (string.IsNullOrWhiteSpace(formula) || formula.Length > MaximumFormulaLength)
        {
            throw new ExcelFormulaException("Formula must contain 1–8,192 characters.");
        }

        try
        {
            var parser = new FormulaParser(formula);
            var expression = parser.Parse();
            var dependencies = expression.CollectDependencies();
            return new ParsedFormula(expression, dependencies);
        }
        catch (FormulaParseException exception)
        {
            throw new ExcelFormulaException("Formula syntax is invalid: " + exception.Message, exception);
        }
    }

    private static IReadOnlyList<ExcelValue> ResolveRange(
        string firstReference,
        string lastReference,
        Func<string, ExcelValue> cellResolver)
    {
        var first = CellAddress.Parse(firstReference);
        var last = CellAddress.Parse(lastReference);
        var minRow = Math.Min(first.Row, last.Row);
        var maxRow = Math.Max(first.Row, last.Row);
        var minColumn = Math.Min(first.Column, last.Column);
        var maxColumn = Math.Max(first.Column, last.Column);
        var count = (long)(maxRow - minRow + 1) * (maxColumn - minColumn + 1);
        if (count > MaximumRangeCells)
        {
            return [ExcelValue.Error("#VALUE!")];
        }

        var cells = new List<ExcelValue>((int)count);
        for (var row = minRow; row <= maxRow; row++)
        {
            for (var column = minColumn; column <= maxColumn; column++)
            {
                cells.Add(cellResolver(CellAddress.Format(column, row)));
            }
        }

        return cells;
    }

    private static string NormalizeCellReference(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            throw new ExcelFormulaException("A cell reference cannot be blank.");
        }

        return CellAddress.Format(CellAddress.Parse(reference).Column, CellAddress.Parse(reference).Row);
    }

    private enum VisitState
    {
        Visiting,
        Complete
    }

    private sealed record ParsedFormula(FormulaExpression Expression, IReadOnlySet<string> Dependencies);

    private sealed class EvaluationContext(
        Func<string, ExcelValue> cellResolver,
        Func<string, string, Func<string, ExcelValue>, IReadOnlyList<ExcelValue>> rangeResolver)
    {
        public ExcelValue ResolveCell(string reference) => cellResolver(reference);
        public IReadOnlyList<ExcelValue> ResolveRange(string first, string last) =>
            rangeResolver(first, last, cellResolver);
    }

    private readonly record struct FormulaResult(
        ExcelValue Value,
        IReadOnlyList<ExcelValue>? RangeValues = null,
        bool IsCellReference = false)
    {
        public ExcelValue AsScalar() =>
            RangeValues is null
                ? Value
                : RangeValues.Count == 1 ? RangeValues[0] : ExcelValue.Error("#VALUE!");

        public IReadOnlyList<ExcelValue> AsValues() => RangeValues ?? [Value];
        public bool IsRange => RangeValues is not null;
        public bool IsReferenceOrRange => IsCellReference || IsRange;
        public static FormulaResult Scalar(ExcelValue value) => new(value);
        public static FormulaResult Reference(ExcelValue value) => new(value, IsCellReference: true);
        public static FormulaResult Range(IReadOnlyList<ExcelValue> values) => new(ExcelValue.Blank, values);
    }

    private abstract class FormulaExpression
    {
        public abstract FormulaResult Evaluate(EvaluationContext context);
        public abstract HashSet<string> CollectDependencies();
    }

    private sealed class ConstantExpression(ExcelValue value) : FormulaExpression
    {
        public override FormulaResult Evaluate(EvaluationContext context) => FormulaResult.Scalar(value);
        public override HashSet<string> CollectDependencies() => new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class CellExpression(string reference) : FormulaExpression
    {
        public override FormulaResult Evaluate(EvaluationContext context) =>
            FormulaResult.Reference(context.ResolveCell(reference));

        public override HashSet<string> CollectDependencies() =>
            new([reference], StringComparer.OrdinalIgnoreCase);
    }

    private sealed class RangeExpression(string first, string last) : FormulaExpression
    {
        public override FormulaResult Evaluate(EvaluationContext context) =>
            FormulaResult.Range(context.ResolveRange(first, last));

        public override HashSet<string> CollectDependencies()
        {
            var firstCell = CellAddress.Parse(first);
            var lastCell = CellAddress.Parse(last);
            var minRow = Math.Min(firstCell.Row, lastCell.Row);
            var maxRow = Math.Max(firstCell.Row, lastCell.Row);
            var minColumn = Math.Min(firstCell.Column, lastCell.Column);
            var maxColumn = Math.Max(firstCell.Column, lastCell.Column);
            var count = (long)(maxRow - minRow + 1) * (maxColumn - minColumn + 1);
            if (count > MaximumRangeCells)
            {
                throw new FormulaParseException("The referenced range exceeds the 100,000-cell calculation limit.");
            }

            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var row = minRow; row <= maxRow; row++)
            {
                for (var column = minColumn; column <= maxColumn; column++)
                {
                    result.Add(CellAddress.Format(column, row));
                }
            }

            return result;
        }
    }

    private sealed class NameExpression : FormulaExpression
    {
        public override FormulaResult Evaluate(EvaluationContext context) =>
            FormulaResult.Scalar(ExcelValue.Error("#NAME?"));

        public override HashSet<string> CollectDependencies() =>
            new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class UnaryExpression(TokenType operation, FormulaExpression operand) : FormulaExpression
    {
        public override FormulaResult Evaluate(EvaluationContext context)
        {
            var value = operand.Evaluate(context).AsScalar();
            if (value.IsError) return FormulaResult.Scalar(value);
            if (!TryNumber(value, out var number, out var error))
                return FormulaResult.Scalar(error);

            return FormulaResult.Scalar(operation switch
            {
                TokenType.Plus => ExcelValue.FromNumber(number),
                TokenType.Minus => ExcelValue.FromNumber(-number),
                _ => ExcelValue.Error("#VALUE!")
            });
        }

        public override HashSet<string> CollectDependencies() => operand.CollectDependencies();
    }

    private sealed class PercentExpression(FormulaExpression operand) : FormulaExpression
    {
        public override FormulaResult Evaluate(EvaluationContext context)
        {
            var value = operand.Evaluate(context).AsScalar();
            if (value.IsError) return FormulaResult.Scalar(value);
            if (!TryNumber(value, out var number, out var error))
                return FormulaResult.Scalar(error);
            return FormulaResult.Scalar(ExcelValue.FromNumber(number / 100));
        }

        public override HashSet<string> CollectDependencies() => operand.CollectDependencies();
    }

    private sealed class BinaryExpression(
        TokenType operation,
        FormulaExpression left,
        FormulaExpression right) : FormulaExpression
    {
        public override FormulaResult Evaluate(EvaluationContext context)
        {
            var leftValue = left.Evaluate(context).AsScalar();
            if (leftValue.IsError) return FormulaResult.Scalar(leftValue);
            var rightValue = right.Evaluate(context).AsScalar();
            if (rightValue.IsError) return FormulaResult.Scalar(rightValue);

            return FormulaResult.Scalar(ApplyBinary(operation, leftValue, rightValue));
        }

        public override HashSet<string> CollectDependencies()
        {
            var dependencies = left.CollectDependencies();
            dependencies.UnionWith(right.CollectDependencies());
            return dependencies;
        }
    }

    private sealed class FunctionExpression(
        string name,
        IReadOnlyList<FormulaExpression> arguments) : FormulaExpression
    {
        public override FormulaResult Evaluate(EvaluationContext context)
        {
            var function = name.ToUpperInvariant();

            if (function == "IF")
            {
                if (arguments.Count is < 2 or > 3) return FormulaResult.Scalar(ExcelValue.Error("#VALUE!"));
                var condition = arguments[0].Evaluate(context).AsScalar();
                if (!TryBoolean(condition, out var truth, out var error)) return FormulaResult.Scalar(error);
                var selected = truth ? arguments[1] : arguments.Count == 3
                    ? arguments[2]
                    : new ConstantExpression(ExcelValue.FromBoolean(false));
                return FormulaResult.Scalar(selected.Evaluate(context).AsScalar());
            }

            if (function is "IFERROR" or "IFNA")
            {
                if (arguments.Count != 2) return FormulaResult.Scalar(ExcelValue.Error("#VALUE!"));
                var first = arguments[0].Evaluate(context).AsScalar();
                var shouldFallback = function == "IFERROR"
                    ? first.IsError
                    : first.ErrorCode == "#N/A";
                return FormulaResult.Scalar(shouldFallback
                    ? arguments[1].Evaluate(context).AsScalar()
                    : first);
            }

            var evaluated = arguments.Select(argument => argument.Evaluate(context)).ToArray();
            var values = evaluated.SelectMany(item => item.AsValues()).ToArray();
            var firstError = values.FirstOrDefault(value => value.IsError);
            if (firstError.IsError && function is not ("COUNT" or "COUNTA" or "COUNTBLANK" or "ISBLANK" or "ISNUMBER" or "ISTEXT" or "ISLOGICAL"))
                return FormulaResult.Scalar(firstError);

            return FormulaResult.Scalar(ApplyFunction(function, evaluated, values));
        }

        public override HashSet<string> CollectDependencies()
        {
            var dependencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var argument in arguments)
            {
                dependencies.UnionWith(argument.CollectDependencies());
            }

            return dependencies;
        }
    }

    private static ExcelValue ApplyBinary(TokenType operation, ExcelValue left, ExcelValue right)
    {
        if (operation == TokenType.Amp)
            return ExcelValue.FromText(left.ToInvariantString() + right.ToInvariantString());

        if (operation is TokenType.Equal or TokenType.NotEqual or TokenType.Less or TokenType.LessEqual
            or TokenType.Greater or TokenType.GreaterEqual)
        {
            var comparison = Compare(left, right);
            return ExcelValue.FromBoolean(operation switch
            {
                TokenType.Equal => comparison == 0,
                TokenType.NotEqual => comparison != 0,
                TokenType.Less => comparison < 0,
                TokenType.LessEqual => comparison <= 0,
                TokenType.Greater => comparison > 0,
                TokenType.GreaterEqual => comparison >= 0,
                _ => false
            });
        }

        if (!TryNumber(left, out var leftNumber, out var leftError)) return leftError;
        if (!TryNumber(right, out var rightNumber, out var rightError)) return rightError;

        return operation switch
        {
            TokenType.Plus => ExcelValue.FromNumber(leftNumber + rightNumber),
            TokenType.Minus => ExcelValue.FromNumber(leftNumber - rightNumber),
            TokenType.Star => ExcelValue.FromNumber(leftNumber * rightNumber),
            TokenType.Slash => rightNumber == 0
                ? ExcelValue.Error("#DIV/0!")
                : ExcelValue.FromNumber(leftNumber / rightNumber),
            TokenType.Caret => ExcelValue.FromNumber(Math.Pow(leftNumber, rightNumber)),
            _ => ExcelValue.Error("#VALUE!")
        };
    }

    private static ExcelValue ApplyFunction(
        string function,
        IReadOnlyList<FormulaResult> arguments,
        IReadOnlyList<ExcelValue> allValues)
    {
        switch (function)
        {
            case "SUM":
                return Aggregate(arguments, AggregateMode.Sum);
            case "AVERAGE":
                return Aggregate(arguments, AggregateMode.Average);
            case "MIN":
                return Aggregate(arguments, AggregateMode.Minimum);
            case "MAX":
                return Aggregate(arguments, AggregateMode.Maximum);
            case "COUNT":
                return ExcelValue.FromNumber(CountNumericArguments(arguments));
            case "COUNTA":
                return ExcelValue.FromNumber(allValues.Count(value => value.Kind != ExcelValueKind.Blank));
            case "COUNTBLANK":
                return arguments.Count == 1 && arguments[0].IsReferenceOrRange
                    ? ExcelValue.FromNumber(arguments[0].AsValues().Count(value => value.Kind == ExcelValueKind.Blank))
                    : ExcelValue.Error("#VALUE!");
            case "AND":
                return BooleanAggregate(allValues, requireAll: true);
            case "OR":
                return BooleanAggregate(allValues, requireAll: false);
            case "NOT":
                return SingleBoolean(arguments, value => !value);
            case "ABS":
                return SingleNumber(arguments, Math.Abs);
            case "SQRT":
                return SingleNumber(arguments, value => value < 0 ? double.NaN : Math.Sqrt(value));
            case "INT":
                return SingleNumber(arguments, Math.Floor);
            case "ROUND":
                return Round(arguments, RoundMode.Nearest);
            case "ROUNDUP":
                return Round(arguments, RoundMode.Up);
            case "ROUNDDOWN":
                return Round(arguments, RoundMode.Down);
            case "MOD":
                return Mod(arguments);
            case "POWER":
                return TwoNumbers(arguments, Math.Pow);
            case "LEN":
                return SingleText(arguments, value => value.Length);
            case "LEFT":
                return LeftRight(arguments, left: true);
            case "RIGHT":
                return LeftRight(arguments, left: false);
            case "MID":
                return Mid(arguments);
            case "UPPER":
                return SingleTextValue(arguments, value => value.ToUpperInvariant());
            case "LOWER":
                return SingleTextValue(arguments, value => value.ToLowerInvariant());
            case "TRIM":
                return SingleTextValue(arguments, value => string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
            case "CONCAT":
            case "CONCATENATE":
                return ExcelValue.FromText(string.Concat(allValues.Select(value => value.ToInvariantString())));
            case "ISNUMBER":
                return SinglePredicate(arguments, value => value.Kind == ExcelValueKind.Number);
            case "ISTEXT":
                return SinglePredicate(arguments, value => value.Kind == ExcelValueKind.Text);
            case "ISBLANK":
                return SinglePredicate(arguments, value => value.Kind == ExcelValueKind.Blank);
            case "ISLOGICAL":
                return SinglePredicate(arguments, value => value.Kind == ExcelValueKind.Boolean);
            case "IF":
            case "IFERROR":
            case "IFNA":
                return ExcelValue.Error("#VALUE!");
            default:
                return ExcelValue.Error("#NAME?");
        }
    }

    private enum AggregateMode
    {
        Sum,
        Average,
        Minimum,
        Maximum
    }

    /// <summary>
    /// Applies function-specific argument coercion while preserving the distinction between
    /// direct scalar arguments and cell/range references. Excel intentionally treats these
    /// differently for common aggregate functions.
    /// </summary>
    private static ExcelValue Aggregate(
        IReadOnlyList<FormulaResult> arguments,
        AggregateMode mode)
    {
        var numbers = new List<double>();
        foreach (var argument in arguments)
        {
            if (argument.IsRange)
            {
                foreach (var value in argument.AsValues())
                {
                    if (value.IsError) return value;
                    if (value.Kind == ExcelValueKind.Number) numbers.Add(value.Number);
                }

                continue;
            }

            var scalar = argument.AsScalar();
            if (scalar.IsError) return scalar;

            if (argument.IsCellReference)
            {
                if (scalar.Kind == ExcelValueKind.Number) numbers.Add(scalar.Number);
                continue;
            }

            switch (scalar.Kind)
            {
                case ExcelValueKind.Number:
                    numbers.Add(scalar.Number);
                    break;

                case ExcelValueKind.Boolean when mode is AggregateMode.Sum
                    or AggregateMode.Minimum or AggregateMode.Maximum:
                    numbers.Add(scalar.Boolean ? 1d : 0d);
                    break;

                case ExcelValueKind.Text when mode is AggregateMode.Sum
                    or AggregateMode.Minimum or AggregateMode.Maximum:
                    if (TryParseNumericText(scalar.Text, out var parsed))
                    {
                        numbers.Add(parsed);
                    }
                    else
                    {
                        return ExcelValue.Error("#VALUE!");
                    }
                    break;

                case ExcelValueKind.Text when mode == AggregateMode.Average:
                    // Excel AVERAGE ignores numeric text entered directly as an argument.
                    if (!TryParseNumericText(scalar.Text, out _))
                        return ExcelValue.Error("#VALUE!");
                    break;

                case ExcelValueKind.Blank:
                case ExcelValueKind.Boolean:
                    // AVERAGE ignores direct logical values; blank values do not count.
                    break;

                default:
                    break;
            }
        }

        return mode switch
        {
            AggregateMode.Sum => ExcelValue.FromNumber(numbers.Sum()),
            AggregateMode.Average => numbers.Count == 0
                ? ExcelValue.Error("#DIV/0!")
                : ExcelValue.FromNumber(numbers.Average()),
            AggregateMode.Minimum => ExcelValue.FromNumber(numbers.Count == 0 ? 0 : numbers.Min()),
            AggregateMode.Maximum => ExcelValue.FromNumber(numbers.Count == 0 ? 0 : numbers.Max()),
            _ => ExcelValue.Error("#VALUE!")
        };
    }

    private static int CountNumericArguments(IReadOnlyList<FormulaResult> arguments)
    {
        var count = 0;
        foreach (var argument in arguments)
        {
            if (argument.IsRange)
            {
                count += argument.AsValues().Count(value => value.Kind == ExcelValueKind.Number);
                continue;
            }

            var value = argument.AsScalar();
            if (argument.IsCellReference)
            {
                if (value.Kind == ExcelValueKind.Number) count++;
                continue;
            }

            if (value.Kind is ExcelValueKind.Number or ExcelValueKind.Boolean)
            {
                count++;
            }
            else if (value.Kind == ExcelValueKind.Text && TryParseNumericText(value.Text, out _))
            {
                count++;
            }
        }

        return count;
    }

    private static bool TryParseNumericText(string? value, out double number)
    {
        return double.TryParse(
            value,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out number)
            && double.IsFinite(number);
    }

    private static ExcelValue BooleanAggregate(IReadOnlyList<ExcelValue> values, bool requireAll)
    {
        if (values.Count == 0) return ExcelValue.Error("#VALUE!");
        var sawValue = false;
        foreach (var value in values)
        {
            if (value.Kind == ExcelValueKind.Blank) continue;
            if (!TryBoolean(value, out var truth, out var error)) return error;
            sawValue = true;
            if (requireAll && !truth) return ExcelValue.FromBoolean(false);
            if (!requireAll && truth) return ExcelValue.FromBoolean(true);
        }

        return ExcelValue.FromBoolean(!sawValue || requireAll);
    }

    private static ExcelValue SingleNumber(IReadOnlyList<FormulaResult> arguments, Func<double, double> operation)
    {
        if (arguments.Count != 1) return ExcelValue.Error("#VALUE!");
        if (!TryNumber(arguments[0].AsScalar(), out var number, out var error)) return error;
        var result = operation(number);
        return double.IsFinite(result) ? ExcelValue.FromNumber(result) : ExcelValue.Error("#NUM!");
    }

    private static ExcelValue TwoNumbers(
        IReadOnlyList<FormulaResult> arguments,
        Func<double, double, double> operation)
    {
        if (arguments.Count != 2) return ExcelValue.Error("#VALUE!");
        if (!TryNumber(arguments[0].AsScalar(), out var left, out var leftError)) return leftError;
        if (!TryNumber(arguments[1].AsScalar(), out var right, out var rightError)) return rightError;
        var result = operation(left, right);
        return double.IsFinite(result) ? ExcelValue.FromNumber(result) : ExcelValue.Error("#NUM!");
    }

    private static ExcelValue Mod(IReadOnlyList<FormulaResult> arguments)
    {
        if (arguments.Count != 2) return ExcelValue.Error("#VALUE!");
        if (!TryNumber(arguments[0].AsScalar(), out var dividend, out var dividendError))
            return dividendError;
        if (!TryNumber(arguments[1].AsScalar(), out var divisor, out var divisorError))
            return divisorError;
        if (divisor == 0) return ExcelValue.Error("#DIV/0!");

        var result = dividend - divisor * Math.Floor(dividend / divisor);
        return double.IsFinite(result) ? ExcelValue.FromNumber(result) : ExcelValue.Error("#NUM!");
    }

    private static ExcelValue Round(IReadOnlyList<FormulaResult> arguments, RoundMode mode)
    {
        if (arguments.Count is < 1 or > 2) return ExcelValue.Error("#VALUE!");
        if (!TryNumber(arguments[0].AsScalar(), out var number, out var numberError)) return numberError;
        var digits = 0;
        if (arguments.Count == 2)
        {
            if (!TryNumber(arguments[1].AsScalar(), out var digitValue, out var digitError)) return digitError;
            if (digitValue is < -15 or > 15) return ExcelValue.Error("#NUM!");
            digits = (int)Math.Truncate(digitValue);
        }

        var factor = Math.Pow(10, digits);
        var scaled = number * factor;
        if (!double.IsFinite(scaled)) return ExcelValue.Error("#NUM!");
        var rounded = mode switch
        {
            RoundMode.Nearest => Math.Round(scaled, MidpointRounding.AwayFromZero),
            RoundMode.Up => Math.Sign(scaled) * Math.Ceiling(Math.Abs(scaled)),
            RoundMode.Down => Math.Truncate(scaled),
            _ => scaled
        };
        return ExcelValue.FromNumber(rounded / factor);
    }

    private static ExcelValue SingleText(IReadOnlyList<FormulaResult> arguments, Func<string, int> operation)
    {
        var value = SingleTextValue(arguments, text => operation(text).ToString(CultureInfo.InvariantCulture));
        if (value.IsError) return value;
        return double.TryParse(value.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? ExcelValue.FromNumber(number)
            : ExcelValue.Error("#VALUE!");
    }

    private static ExcelValue SingleTextValue(IReadOnlyList<FormulaResult> arguments, Func<string, string> operation)
    {
        if (arguments.Count != 1) return ExcelValue.Error("#VALUE!");
        var value = arguments[0].AsScalar();
        if (value.IsError) return value;
        return ExcelValue.FromText(operation(value.ToInvariantString()));
    }

    private static ExcelValue LeftRight(IReadOnlyList<FormulaResult> arguments, bool left)
    {
        if (arguments.Count is < 1 or > 2) return ExcelValue.Error("#VALUE!");
        var source = arguments[0].AsScalar().ToInvariantString();
        var count = 1;
        if (arguments.Count == 2)
        {
            if (!TryNumber(arguments[1].AsScalar(), out var countValue, out var error)) return error;
            if (countValue < 0 || countValue > MaximumFormulaLength) return ExcelValue.Error("#VALUE!");
            count = (int)Math.Truncate(countValue);
        }

        count = Math.Min(count, source.Length);
        return ExcelValue.FromText(left ? source[..count] : source[(source.Length - count)..]);
    }

    private static ExcelValue Mid(IReadOnlyList<FormulaResult> arguments)
    {
        if (arguments.Count != 3) return ExcelValue.Error("#VALUE!");
        var source = arguments[0].AsScalar().ToInvariantString();
        if (!TryNumber(arguments[1].AsScalar(), out var start, out var startError)) return startError;
        if (!TryNumber(arguments[2].AsScalar(), out var length, out var lengthError)) return lengthError;
        if (start < 1 || length < 0 || length > MaximumFormulaLength) return ExcelValue.Error("#VALUE!");
        var index = (int)Math.Min(source.Length, Math.Truncate(start) - 1);
        var count = (int)Math.Min(source.Length - index, Math.Truncate(length));
        return ExcelValue.FromText(source.Substring(index, count));
    }

    private static ExcelValue SinglePredicate(
        IReadOnlyList<FormulaResult> arguments,
        Func<ExcelValue, bool> predicate)
    {
        if (arguments.Count != 1) return ExcelValue.Error("#VALUE!");
        return ExcelValue.FromBoolean(predicate(arguments[0].AsScalar()));
    }

    private static ExcelValue SingleBoolean(
        IReadOnlyList<FormulaResult> arguments,
        Func<bool, bool> operation)
    {
        if (arguments.Count != 1) return ExcelValue.Error("#VALUE!");
        return TryBoolean(arguments[0].AsScalar(), out var value, out var error)
            ? ExcelValue.FromBoolean(operation(value))
            : error;
    }

    private static bool TryNumber(ExcelValue value, out double number, out ExcelValue error)
    {
        error = ExcelValue.Error("#VALUE!");
        number = 0;
        if (value.IsError)
        {
            error = value;
            return false;
        }

        switch (value.Kind)
        {
            case ExcelValueKind.Number:
                number = value.Number;
                return true;
            case ExcelValueKind.Boolean:
                number = value.Boolean ? 1 : 0;
                return true;
            case ExcelValueKind.Blank:
                number = 0;
                return true;
            case ExcelValueKind.Text when double.TryParse(
                value.Text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var parsed) && double.IsFinite(parsed):
                number = parsed;
                return true;
            default:
                return false;
        }
    }

    private static bool TryBoolean(ExcelValue value, out bool result, out ExcelValue error)
    {
        error = ExcelValue.Error("#VALUE!");
        result = false;
        if (value.IsError)
        {
            error = value;
            return false;
        }

        switch (value.Kind)
        {
            case ExcelValueKind.Boolean:
                result = value.Boolean;
                return true;
            case ExcelValueKind.Number:
                result = value.Number != 0;
                return true;
            case ExcelValueKind.Blank:
                result = false;
                return true;
            case ExcelValueKind.Text when bool.TryParse(value.Text, out var parsed):
                result = parsed;
                return true;
            default:
                return false;
        }
    }

    private static int Compare(ExcelValue left, ExcelValue right)
    {
        if (TryNumber(left, out var leftNumber, out _) && TryNumber(right, out var rightNumber, out _))
            return leftNumber.CompareTo(rightNumber);

        if (left.Kind == ExcelValueKind.Boolean && right.Kind == ExcelValueKind.Boolean)
            return left.Boolean.CompareTo(right.Boolean);

        return string.Compare(
            left.ToInvariantString(),
            right.ToInvariantString(),
            StringComparison.OrdinalIgnoreCase);
    }

    private enum RoundMode
    {
        Nearest,
        Up,
        Down
    }

    private sealed class FormulaParser
    {
        private readonly string source;
        private int position;
        private Token current;
        private int nestingDepth;
        private int functionNestingDepth;

        public FormulaParser(string formula)
        {
            source = formula[0] == '=' ? formula[1..] : formula;
            if (source.Length == 0) throw new FormulaParseException("Formula expression is empty.");
            current = NextToken();
        }

        public FormulaExpression Parse()
        {
            var expression = ParseExpression(0);
            if (current.Type != TokenType.End)
                throw new FormulaParseException($"Unexpected token '{current.Lexeme}'.");
            return expression;
        }

        private FormulaExpression ParseExpression(int minimumPrecedence)
        {
            EnterNesting();
            try
            {
                var left = ParseUnary();
                while (true)
                {
                    if (current.Type == TokenType.Percent && 6 >= minimumPrecedence)
                    {
                        Advance();
                        left = new PercentExpression(left);
                        continue;
                    }

                    var precedence = GetPrecedence(current.Type);
                    if (precedence < minimumPrecedence) break;

                    var operation = current.Type;
                    Advance();
                    var nextMinimum = operation == TokenType.Caret ? precedence : precedence + 1;
                    var right = ParseExpression(nextMinimum);
                    left = new BinaryExpression(operation, left, right);
                }

                return left;
            }
            finally
            {
                ExitNesting();
            }
        }

        private FormulaExpression ParseUnary()
        {
            if (current.Type is TokenType.Plus or TokenType.Minus)
            {
                var operation = current.Type;
                Advance();
                // Exponentiation binds more tightly than a leading sign.
                return new UnaryExpression(operation, ParseExpression(5));
            }

            return ParsePrimary();
        }

        private FormulaExpression ParsePrimary()
        {
            switch (current.Type)
            {
                case TokenType.Number:
                {
                    var value = double.Parse(current.Lexeme, NumberStyles.Float, CultureInfo.InvariantCulture);
                    Advance();
                    return new ConstantExpression(ExcelValue.FromNumber(value));
                }
                case TokenType.String:
                {
                    var value = current.Lexeme;
                    Advance();
                    return new ConstantExpression(ExcelValue.FromText(value));
                }
                case TokenType.Error:
                {
                    var error = current.Lexeme;
                    Advance();
                    return new ConstantExpression(ExcelValue.Error(error));
                }
                case TokenType.Cell:
                {
                    var first = current.Lexeme;
                    Advance();
                    if (current.Type != TokenType.Colon)
                        return new CellExpression(first);
                    Advance();
                    if (current.Type != TokenType.Cell)
                        throw new FormulaParseException("A range requires a cell reference after ':'.");
                    var last = current.Lexeme;
                    Advance();
                    return new RangeExpression(first, last);
                }
                case TokenType.Identifier:
                {
                    var name = current.Lexeme;
                    Advance();
                    if (current.Type != TokenType.LeftParenthesis)
                    {
                        if (string.Equals(name, "TRUE", StringComparison.OrdinalIgnoreCase))
                            return new ConstantExpression(ExcelValue.FromBoolean(true));
                        if (string.Equals(name, "FALSE", StringComparison.OrdinalIgnoreCase))
                            return new ConstantExpression(ExcelValue.FromBoolean(false));
                        return new NameExpression();
                    }

                    if (functionNestingDepth >= MaximumFunctionNestingDepth)
                        throw new FormulaParseException(
                            $"Function nesting exceeds the {MaximumFunctionNestingDepth}-level Excel compatibility limit.");

                    functionNestingDepth++;
                    try
                    {
                        Advance();
                        var arguments = new List<FormulaExpression>();
                        if (current.Type != TokenType.RightParenthesis)
                        {
                            while (true)
                            {
                                arguments.Add(ParseExpression(0));
                                if (arguments.Count > MaximumFunctionArguments)
                                    throw new FormulaParseException(
                                        $"A function cannot contain more than {MaximumFunctionArguments} arguments.");
                                if (current.Type != TokenType.Comma) break;
                                Advance();
                            }
                        }

                        Expect(TokenType.RightParenthesis);
                        return new FunctionExpression(name, arguments);
                    }
                    finally
                    {
                        functionNestingDepth--;
                    }
                }
                case TokenType.LeftParenthesis:
                    Advance();
                    var expression = ParseExpression(0);
                    Expect(TokenType.RightParenthesis);
                    return expression;
                default:
                    throw new FormulaParseException($"Unexpected token '{current.Lexeme}'.");
            }
        }

        private void EnterNesting()
        {
            nestingDepth++;
            if (nestingDepth > MaximumNestingDepth)
                throw new FormulaParseException("Formula nesting exceeds 128 levels.");
        }

        private void ExitNesting() => nestingDepth--;

        private void Expect(TokenType type)
        {
            if (current.Type != type)
                throw new FormulaParseException($"Expected {type}, found '{current.Lexeme}'.");
            Advance();
        }

        private void Advance() => current = NextToken();

        private Token NextToken()
        {
            while (position < source.Length && char.IsWhiteSpace(source[position]))
                position++;

            if (position >= source.Length)
                return new Token(TokenType.End, string.Empty);

            var start = position;
            var character = source[position++];
            switch (character)
            {
                case '+': return new Token(TokenType.Plus, "+");
                case '-': return new Token(TokenType.Minus, "-");
                case '*': return new Token(TokenType.Star, "*");
                case '/': return new Token(TokenType.Slash, "/");
                case '^': return new Token(TokenType.Caret, "^");
                case '&': return new Token(TokenType.Amp, "&");
                case '%': return new Token(TokenType.Percent, "%");
                case ':': return new Token(TokenType.Colon, ":");
                case ',': return new Token(TokenType.Comma, ",");
                case '(': return new Token(TokenType.LeftParenthesis, "(");
                case ')': return new Token(TokenType.RightParenthesis, ")");
                case '=': return new Token(TokenType.Equal, "=");
                case '<':
                    if (Match('=')) return new Token(TokenType.LessEqual, "<=");
                    if (Match('>')) return new Token(TokenType.NotEqual, "<>");
                    return new Token(TokenType.Less, "<");
                case '>':
                    if (Match('=')) return new Token(TokenType.GreaterEqual, ">=");
                    return new Token(TokenType.Greater, ">");
                case '"':
                    return ReadString();
                case '#':
                {
                    string[] errorCodes =
                    [
                        "#GETTING_DATA", "#DIV/0!", "#VALUE!", "#REF!", "#NAME?",
                        "#NUM!", "#N/A", "#NULL!", "#SPILL!", "#CALC!", "#FIELD!",
                        "#BLOCKED!", "#UNKNOWN!", "#BUSY!", "#CONNECT!"
                    ];
                    var matched = errorCodes.FirstOrDefault(code =>
                        source.AsSpan(start).StartsWith(code, StringComparison.OrdinalIgnoreCase));
                    if (matched is null)
                        throw new FormulaParseException("Unknown spreadsheet error literal.");
                    position = start + matched.Length;
                    return new Token(TokenType.Error, matched.ToUpperInvariant());
                }
            }

            if (char.IsAsciiDigit(character) || character == '.')
            {
                return ReadNumber(start);
            }

            if (char.IsAsciiLetter(character) || character is '_' or '$')
            {
                return ReadIdentifierOrCell(start);
            }

            throw new FormulaParseException($"Unsupported character '{character}'.");
        }

        private Token ReadString()
        {
            var builder = new StringBuilder();
            while (position < source.Length)
            {
                var character = source[position++];
                if (character != '"')
                {
                    builder.Append(character);
                    continue;
                }

                if (position < source.Length && source[position] == '"')
                {
                    position++;
                    builder.Append('"');
                    continue;
                }

                return new Token(TokenType.String, builder.ToString());
            }

            throw new FormulaParseException("A text literal is missing its closing quote.");
        }

        private Token ReadNumber(int start)
        {
            while (position < source.Length && char.IsAsciiDigit(source[position])) position++;
            if (position < source.Length && source[position] == '.')
            {
                position++;
                while (position < source.Length && char.IsAsciiDigit(source[position])) position++;
            }

            if (position < source.Length && source[position] is 'e' or 'E')
            {
                position++;
                if (position < source.Length && source[position] is '+' or '-') position++;
                var exponentStart = position;
                while (position < source.Length && char.IsAsciiDigit(source[position])) position++;
                if (position == exponentStart)
                    throw new FormulaParseException("Scientific notation exponent is incomplete.");
            }

            var lexeme = source[start..position];
            if (!double.TryParse(lexeme, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                || !double.IsFinite(value))
                throw new FormulaParseException("Numeric literal is invalid or outside the finite range.");
            return new Token(TokenType.Number, lexeme);
        }

        private Token ReadIdentifierOrCell(int start)
        {
            while (position < source.Length
                && (char.IsAsciiLetterOrDigit(source[position]) || source[position] is '_' or '$' or '.'))
                position++;

            var lexeme = source[start..position];
            var lookAhead = position;
            while (lookAhead < source.Length && char.IsWhiteSpace(source[lookAhead])) lookAhead++;
            if (lookAhead < source.Length && source[lookAhead] == '(')
                return new Token(TokenType.Identifier, lexeme);

            if (CellAddress.TryParse(lexeme, out _))
                return new Token(TokenType.Cell, CellAddress.Normalize(lexeme));

            return new Token(TokenType.Identifier, lexeme);
        }

        private bool Match(char expected)
        {
            if (position >= source.Length || source[position] != expected) return false;
            position++;
            return true;
        }

        private static int GetPrecedence(TokenType type) => type switch
        {
            TokenType.Equal or TokenType.NotEqual or TokenType.Less or TokenType.LessEqual
                or TokenType.Greater or TokenType.GreaterEqual => 1,
            TokenType.Amp => 2,
            TokenType.Plus or TokenType.Minus => 3,
            TokenType.Star or TokenType.Slash => 4,
            TokenType.Caret => 5,
            _ => -1
        };
    }

    private enum TokenType
    {
        End,
        Number,
        String,
        Identifier,
        Cell,
        Error,
        Plus,
        Minus,
        Star,
        Slash,
        Caret,
        Amp,
        Percent,
        Equal,
        NotEqual,
        Less,
        LessEqual,
        Greater,
        GreaterEqual,
        Colon,
        Comma,
        LeftParenthesis,
        RightParenthesis
    }

    private sealed record Token(TokenType Type, string Lexeme);

    private sealed class FormulaParseException(string message, Exception? inner = null)
        : Exception(message, inner);

    private static class CellAddress
    {
        public static string Normalize(string reference)
        {
            if (!TryParse(reference, out var address))
                throw new FormulaParseException($"Cell reference '{reference}' is invalid.");
            return Format(address.Column, address.Row);
        }

        public static (int Column, int Row) Parse(string reference)
        {
            if (!TryParse(reference, out var address))
                throw new FormulaParseException($"Cell reference '{reference}' is outside the supported grid.");
            return address;
        }

        public static bool TryParse(string reference, out (int Column, int Row) address)
        {
            address = default;
            if (string.IsNullOrWhiteSpace(reference) || reference.Length > 8) return false;
            var normalized = reference.Replace("$", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
            var split = 0;
            while (split < normalized.Length && char.IsAsciiLetter(normalized[split])) split++;
            if (split is < 1 or > 3 || split == normalized.Length) return false;
            if (!uint.TryParse(normalized[split..], NumberStyles.None, CultureInfo.InvariantCulture, out var row)
                || row is < 1 or > 1_048_576)
                return false;

            var column = 0;
            foreach (var letter in normalized[..split])
            {
                if (letter is < 'A' or > 'Z') return false;
                column = column * 26 + letter - 'A' + 1;
            }

            if (column is < 1 or > 16_384) return false;
            address = (column, (int)row);
            return true;
        }

        public static string Format(int column, int row)
        {
            var remaining = column;
            var letters = new StringBuilder();
            while (remaining > 0)
            {
                remaining--;
                letters.Insert(0, (char)('A' + remaining % 26));
                remaining /= 26;
            }

            return letters.Append(row.ToString(CultureInfo.InvariantCulture)).ToString();
        }
    }
}

public sealed class ExcelFormulaException : Exception
{
    public ExcelFormulaException(string message) : base(message) { }
    public ExcelFormulaException(string message, Exception innerException) : base(message, innerException) { }
}
