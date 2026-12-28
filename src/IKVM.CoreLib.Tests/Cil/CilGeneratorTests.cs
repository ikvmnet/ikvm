using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;

using FluentAssertions;

using IKVM.CoreLib.Tests.Compiler2;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Cil;

/// <summary>
/// The methods of <see cref="CoreLib.Cil.CilGenerator{TClrType, TClrField, TClrMethod, TLabel, TLocal}"/> that write several instructions.
/// </summary>
[TestClass]
public class CilGeneratorTests
{

    /// <summary>
    /// Creates a method with two parameters of a type.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <typeparam name="TResult"></typeparam>
    /// <param name="writeBody"></param>
    /// <returns></returns>
    static Func<T, T, TResult> CreateFunction<T, TResult>(Action<TestCodeGenerator> writeBody)
    {
        var type = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Generated"), AssemblyBuilderAccess.Run).DefineDynamicModule("Generated").DefineType("Generated", TypeAttributes.Public);
        var method = type.DefineMethod("m", MethodAttributes.Public | MethodAttributes.Static, typeof(TResult), [typeof(T), typeof(T)]);
        var il = new TestCodeGenerator(method.GetILGenerator());

        writeBody(il);
        il.Emit(ILOpCode.Ret);
        return (Func<T, T, TResult>)type.CreateType()!.GetMethod("m")!.CreateDelegate(typeof(Func<T, T, TResult>));
    }

    /// <summary>
    /// Writes the load of both arguments.
    /// </summary>
    /// <param name="il"></param>
    static void LoadArguments(TestCodeGenerator il)
    {
        il.EmitLdarg(0);
        il.EmitLdarg(1);
    }

    /// <summary>
    /// The quotient of the lowest int and -1 is too large for an int, and becomes the lowest int again.
    /// </summary>
    /// <param name="dividend"></param>
    /// <param name="divisor"></param>
    /// <param name="quotient"></param>
    /// <param name="remainder"></param>
    [TestMethod]
    [DataRow(7, 2, 3, 1)]
    [DataRow(-7, 2, -3, -1)]
    [DataRow(7, -1, -7, 0)]
    [DataRow(int.MinValue, -1, int.MinValue, 0)]
    public void DivideInt32(int dividend, int divisor, int quotient, int remainder)
    {
        CreateFunction<int, int>(il => { LoadArguments(il); il.EmitDivide(false); })(dividend, divisor).Should().Be(quotient);
        CreateFunction<int, int>(il => { LoadArguments(il); il.EmitRemainder(false); })(dividend, divisor).Should().Be(remainder);
    }

    /// <summary>
    /// The same for longs.
    /// </summary>
    /// <param name="dividend"></param>
    /// <param name="divisor"></param>
    /// <param name="quotient"></param>
    /// <param name="remainder"></param>
    [TestMethod]
    [DataRow(7L, 2L, 3L, 1L)]
    [DataRow(-7L, 2L, -3L, -1L)]
    [DataRow(7L, -1L, -7L, 0L)]
    [DataRow(long.MinValue, -1L, long.MinValue, 0L)]
    public void DivideInt64(long dividend, long divisor, long quotient, long remainder)
    {
        CreateFunction<long, long>(il => { LoadArguments(il); il.EmitDivide(true); })(dividend, divisor).Should().Be(quotient);
        CreateFunction<long, long>(il => { LoadArguments(il); il.EmitRemainder(true); })(dividend, divisor).Should().Be(remainder);
    }

    /// <summary>
    /// A division by zero still throws an exception.
    /// </summary>
    [TestMethod]
    public void DivideByZero()
    {
        var divide = CreateFunction<int, int>(il => { LoadArguments(il); il.EmitDivide(false); });
        divide.Invoking(f => f(1, 0)).Should().Throw<DivideByZeroException>();
    }

    /// <summary>
    /// The result is 1, 0 or -1, and for a NaN what the caller wants.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="valueForNaN"></param>
    /// <param name="result"></param>
    [TestMethod]
    [DataRow(2.0, 1.0, 1, 1)]
    [DataRow(1.0, 2.0, 1, -1)]
    [DataRow(1.0, 1.0, -1, 0)]
    [DataRow(double.NaN, 1.0, 1, 1)]
    [DataRow(double.NaN, 1.0, -1, -1)]
    [DataRow(1.0, double.NaN, 1, 1)]
    [DataRow(1.0, double.NaN, -1, -1)]
    public void Compare(double first, double second, int valueForNaN, int result)
    {
        CreateFunction<double, int>(il =>
        {
            var firstLocal = il.DeclareLocal(typeof(double));
            var secondLocal = il.DeclareLocal(typeof(double));

            LoadArguments(il);
            il.Emit(ILOpCode.Stloc, secondLocal);
            il.Emit(ILOpCode.Stloc, firstLocal);
            il.EmitCompare(firstLocal, secondLocal, valueForNaN);
        })(first, second).Should().Be(result);
    }

}
