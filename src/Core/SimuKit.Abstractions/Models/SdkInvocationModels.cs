// -----------------------------------------------------------------------
//  <copyright file="SdkInvocationModels.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;

namespace SimuKit.Abstractions.Models;

/// <summary>Portable value kinds supported by SDK invocation contracts.</summary>
public enum SdkValueKind
{
    /// <summary>No value.</summary>
    Null,
    /// <summary>Boolean value.</summary>
    Boolean,
    /// <summary>Signed 64-bit integer value.</summary>
    SignedInteger,
    /// <summary>Unsigned 64-bit integer value.</summary>
    UnsignedInteger,
    /// <summary>IEEE 754 double-precision value.</summary>
    Number,
    /// <summary>Unicode string value.</summary>
    String,
    /// <summary>Owned byte sequence.</summary>
    Bytes,
    /// <summary>Opaque logical handle represented without a native pointer.</summary>
    Handle
}

/// <summary>Immutable typed value used by portable SDK invocation contracts.</summary>
public sealed class SdkValue
{
    private const int MaximumBytes = 16 * 1024 * 1024;
    private const int MaximumStringLength = 1024 * 1024;
    private readonly ImmutableArray<byte> _bytes;

    private SdkValue(SdkValueKind kind, bool boolean = false, long signed = 0, ulong unsigned = 0, double number = 0, string? text = null, ReadOnlySpan<byte> bytes = default)
    {
        Kind = kind;
        Boolean = boolean;
        SignedInteger = signed;
        UnsignedInteger = unsigned;
        Number = number;
        Text = text;
        _bytes = ImmutableArray.Create(bytes.ToArray());
    }

    /// <summary>Value type.</summary>
    public SdkValueKind Kind { get; }
    /// <summary>Boolean value, valid when <see cref="Kind"/> is Boolean.</summary>
    public bool Boolean { get; }
    /// <summary>Signed value, valid when <see cref="Kind"/> is SignedInteger.</summary>
    public long SignedInteger { get; }
    /// <summary>Unsigned value, valid when <see cref="Kind"/> is UnsignedInteger.</summary>
    public ulong UnsignedInteger { get; }
    /// <summary>Numeric value, valid when <see cref="Kind"/> is Number.</summary>
    public double Number { get; }
    /// <summary>String or logical handle value, valid for the corresponding kind.</summary>
    public string? Text { get; }
    /// <summary>Owned immutable bytes, valid when <see cref="Kind"/> is Bytes.</summary>
    public ImmutableArray<byte> Bytes => _bytes;

    /// <summary>Creates a null value.</summary>
    public static SdkValue Null() => new(SdkValueKind.Null);
    /// <summary>Creates a boolean value.</summary>
    public static SdkValue FromBoolean(bool value) => new(SdkValueKind.Boolean, boolean: value);
    /// <summary>Creates a signed integer value.</summary>
    public static SdkValue FromSignedInteger(long value) => new(SdkValueKind.SignedInteger, signed: value);
    /// <summary>Creates an unsigned integer value.</summary>
    public static SdkValue FromUnsignedInteger(ulong value) => new(SdkValueKind.UnsignedInteger, unsigned: value);
    /// <summary>Creates a finite numeric value.</summary>
    public static SdkValue FromNumber(double value) => double.IsFinite(value) ? new(SdkValueKind.Number, number: value) : throw new ArgumentOutOfRangeException(nameof(value));
    /// <summary>Creates a string value.</summary>
    public static SdkValue FromString(string value) => value is null
        ? throw new ArgumentNullException(nameof(value))
        : value.Length <= MaximumStringLength ? new(SdkValueKind.String, text: value) : throw new ArgumentOutOfRangeException(nameof(value));
    /// <summary>Creates an owned bytes value.</summary>
    public static SdkValue FromBytes(ReadOnlySpan<byte> value) => value.Length <= MaximumBytes
        ? new(SdkValueKind.Bytes, bytes: value) : throw new ArgumentOutOfRangeException(nameof(value));
    /// <summary>Creates an opaque logical handle, never a native pointer.</summary>
    public static SdkValue FromHandle(string value) => string.IsNullOrWhiteSpace(value) || value.Length > 256
        ? throw new ArgumentException("Handle must contain between 1 and 256 characters.", nameof(value))
        : new(SdkValueKind.Handle, text: value);
}

/// <summary>Direction of one function argument.</summary>
public enum SdkArgumentDirection
{
    /// <summary>Input value supplied by the caller.</summary>
    Input,
    /// <summary>Output value populated by the invoker.</summary>
    Output,
    /// <summary>Value supplied by the caller and replaced or updated by the invoker.</summary>
    InputOutput
}

/// <summary>Named, typed function argument.</summary>
public sealed record SdkArgument
{
    /// <summary>Creates an SDK argument.</summary>
    public SdkArgument(string name, SdkArgumentDirection direction, SdkValue value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 128) throw new ArgumentOutOfRangeException(nameof(name), "Argument names are limited to 128 characters.");
        ArgumentNullException.ThrowIfNull(value);
        Name = name;
        Direction = direction;
        Value = value;
    }

    /// <summary>Stable argument identifier from the SDK definition.</summary>
    public string Name { get; }
    /// <summary>Input/output direction.</summary>
    public SdkArgumentDirection Direction { get; }
    /// <summary>Typed argument value.</summary>
    public SdkValue Value { get; }
}

/// <summary>Portable function invocation with correlation, timeout and optional logical handle.</summary>
public sealed record SdkFunctionInvocation
{
    /// <summary>Creates a validated invocation.</summary>
    public SdkFunctionInvocation(string functionId, string correlationId, ImmutableArray<SdkArgument> arguments, TimeSpan timeout, string? logicalHandle = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(functionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        if (functionId.Length > 256 || correlationId.Length > 256 || logicalHandle?.Length > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(functionId), "Function, correlation and logical handle identifiers are limited to 256 characters.");
        }
        if (arguments.IsDefault || arguments.Length > 256 || arguments.Any(argument => argument is null))
        {
            throw new ArgumentException("Arguments must be initialized, non-null and limited to 256 entries.", nameof(arguments));
        }

        if (arguments.Select(argument => argument.Name).Distinct(StringComparer.Ordinal).Count() != arguments.Length)
        {
            throw new ArgumentException("Argument names must be unique.", nameof(arguments));
        }

        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(10))
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        FunctionId = functionId;
        CorrelationId = correlationId;
        Arguments = arguments;
        Timeout = timeout;
        LogicalHandle = logicalHandle;
    }

    /// <summary>Extensible, case-sensitive function identifier.</summary>
    public string FunctionId { get; }
    /// <summary>Caller-generated invocation correlation identifier.</summary>
    public string CorrelationId { get; }
    /// <summary>Ordered typed function arguments.</summary>
    public ImmutableArray<SdkArgument> Arguments { get; }
    /// <summary>Maximum duration for the invocation.</summary>
    public TimeSpan Timeout { get; }
    /// <summary>Opaque logical handle, if the function operates on an open SDK session.</summary>
    public string? LogicalHandle { get; }
}

/// <summary>Result of a generic SDK function invocation.</summary>
public sealed record SdkInvocationResult
{
    /// <summary>Creates an invocation result.</summary>
    public SdkInvocationResult(SdkValue? returnValue, string? errorCode, ImmutableArray<SdkArgument> outputArguments)
    {
        if (outputArguments.IsDefault || outputArguments.Length > 256 || outputArguments.Any(argument => argument is null || argument.Direction == SdkArgumentDirection.Input))
        {
            throw new ArgumentException("Output arguments must be initialized, bounded and marked output or input/output.", nameof(outputArguments));
        }

        ReturnValue = returnValue;
        ErrorCode = errorCode;
        OutputArguments = outputArguments;
    }

    /// <summary>Typed return value, if defined by the function.</summary>
    public SdkValue? ReturnValue { get; }
    /// <summary>Exact SDK error code when the invocation failed.</summary>
    public string? ErrorCode { get; }
    /// <summary>Output and input/output values populated by the invoker.</summary>
    public ImmutableArray<SdkArgument> OutputArguments { get; }
}

/// <summary>Action requested by an SDK invocation fault strategy.</summary>
public enum SdkInvocationFaultAction
{
    /// <summary>Continue with the invocation.</summary>
    Continue,
    /// <summary>Delay the invocation using the Engine clock.</summary>
    Delay,
    /// <summary>Return a synthetic SDK error without calling the adapter.</summary>
    Fail
}

/// <summary>Bounded fault decision for one SDK invocation.</summary>
public sealed record SdkInvocationFaultDecision
{
    private SdkInvocationFaultDecision(SdkInvocationFaultAction action, TimeSpan delay, string? errorCode)
    {
        Action = action;
        Delay = delay;
        ErrorCode = errorCode;
    }

    /// <summary>Requested fault action.</summary>
    public SdkInvocationFaultAction Action { get; }
    /// <summary>Delay duration when action is Delay.</summary>
    public TimeSpan Delay { get; }
    /// <summary>Error code when action is Fail.</summary>
    public string? ErrorCode { get; }

    /// <summary>Creates a continue decision.</summary>
    public static SdkInvocationFaultDecision Continue() => new(SdkInvocationFaultAction.Continue, TimeSpan.Zero, null);
    /// <summary>Creates a bounded delay decision.</summary>
    public static SdkInvocationFaultDecision DelayFor(TimeSpan delay)
        => delay > TimeSpan.Zero && delay <= TimeSpan.FromMinutes(10)
            ? new(SdkInvocationFaultAction.Delay, delay, null)
            : throw new ArgumentOutOfRangeException(nameof(delay));
    /// <summary>Creates a synthetic SDK failure decision.</summary>
    public static SdkInvocationFaultDecision Fail(string errorCode)
        => string.IsNullOrWhiteSpace(errorCode) || errorCode.Length > 128
            ? throw new ArgumentException("Fault error code must contain between 1 and 128 characters.", nameof(errorCode))
            : new(SdkInvocationFaultAction.Fail, TimeSpan.Zero, errorCode);
}
