using System;
using System.Collections.Generic;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Static methods that the methods in the tests call. They note what they are called with, so that a test can see what a method has done.
/// </summary>
public static class Lib
{

    [ThreadStatic]
    static List<string>? s_said;

    /// <summary>
    /// Gets what has been said on this thread.
    /// </summary>
    public static List<string> Said => s_said ??= [];

    /// <summary>
    /// Gets or sets what <see cref="callBack"/> does on this thread.
    /// </summary>
    [field: ThreadStatic]
    public static Action? OnCallBack { get; set; }

    /// <summary>
    /// Lets the test do something in the middle of a method.
    /// </summary>
    public static void callBack() => OnCallBack!();

    /// <summary>
    /// Notes a text.
    /// </summary>
    /// <param name="text"></param>
    public static void say(string text) => Said.Add(text);

    /// <summary>
    /// Notes a number.
    /// </summary>
    /// <param name="number"></param>
    public static void say(int number) => Said.Add(number.ToString());

    /// <summary>
    /// Does nothing else than to say that it has been called.
    /// </summary>
    public static void work() => say("work");

    /// <summary>
    /// Does nothing else than to say that it has been called.
    /// </summary>
    public static void close() => say("close");

    /// <summary>
    /// Does nothing else than to say that it has been called.
    /// </summary>
    public static void one() => say("one");

    /// <summary>
    /// Does nothing else than to say that it has been called.
    /// </summary>
    public static void two() => say("two");

    /// <summary>
    /// Does nothing else than to say that it has been called.
    /// </summary>
    public static void three() => say("three");

    /// <summary>
    /// Does nothing else than to say that it has been called.
    /// </summary>
    public static void four() => say("four");

    /// <summary>
    /// Throws an exception.
    /// </summary>
    public static void fail() => throw new Failure("failed");

    /// <summary>
    /// Throws an exception if a condition is true.
    /// </summary>
    /// <param name="condition"></param>
    public static void failIf(bool condition)
    {
        if (condition)
            fail();
    }

    /// <summary>
    /// Throws another exception.
    /// </summary>
    public static void failOtherwise() => throw new JavaRuntimeException("failed otherwise");

    /// <summary>
    /// Notes an exception.
    /// </summary>
    /// <param name="exception"></param>
    public static void log(Exception exception) => say(exception.GetType().Name);

    /// <summary>
    /// Returns the number.
    /// </summary>
    /// <param name="number"></param>
    /// <returns></returns>
    public static int get(int number) => number;

    /// <summary>
    /// Returns the next number each time.
    /// </summary>
    /// <returns></returns>
    public static int next() => Said.Count;

    /// <summary>
    /// Returns a number that isn't exact.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static float getFloat(float value) => value;

    /// <summary>
    /// Returns an object.
    /// </summary>
    /// <returns></returns>
    public static object make() => new Box();

    /// <summary>
    /// Returns the object.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static object same(object value) => value;

    /// <summary>
    /// Returns something that is 0 or 1.
    /// </summary>
    /// <returns></returns>
    public static bool isOpen() => true;

    /// <summary>
    /// Returns an object of a class.
    /// </summary>
    /// <returns></returns>
    public static B makeB() => new();

    /// <summary>
    /// Takes a number.
    /// </summary>
    /// <param name="value"></param>
    public static void use(int value) => say(value);

    /// <summary>
    /// Takes two numbers.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    public static void use(int first, int second) => say($"{first} {second}");

    /// <summary>
    /// Takes three numbers.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="third"></param>
    public static void use(int first, int second, int third) => say($"{first} {second} {third}");

    /// <summary>
    /// Takes an object.
    /// </summary>
    /// <param name="value"></param>
    public static void use(object value) => say(value == null ? "null" : value.GetType().Name);

    /// <summary>
    /// Takes two objects.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    public static void use(object first, object second) => say(ReferenceEquals(first, second) ? "same" : "different");

    /// <summary>
    /// Takes an object and a number.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    public static void use(object first, int second) => say($"{first} {second}");

    /// <summary>
    /// Takes numbers of different sizes.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="third"></param>
    public static void use(long first, int second, long third) => say($"{first} {second} {third}");

    /// <summary>
    /// Takes a value of each kind.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="third"></param>
    /// <param name="fourth"></param>
    /// <param name="fifth"></param>
    public static void use(int first, float second, long third, double fourth, string fifth) => say($"{first} {second} {third} {fourth} {fifth}");

    /// <summary>
    /// Takes two objects and a number between them.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="third"></param>
    public static void use(int first, object second, int third) => say($"{first} {second} {third}");

    /// <summary>
    /// Takes a number that is 0 or 1.
    /// </summary>
    /// <param name="value"></param>
    public static void use(bool value) => say(value ? "true" : "false");

    /// <summary>
    /// Takes many numbers.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="third"></param>
    /// <param name="fourth"></param>
    /// <param name="fifth"></param>
    /// <param name="sixth"></param>
    public static void six(int first, int second, int third, int fourth, int fifth, int sixth) => say($"{first} {second} {third} {fourth} {fifth} {sixth}");

    /// <summary>
    /// Takes an object of a class.
    /// </summary>
    /// <param name="value"></param>
    public static void useA(A value) => say(value.GetType().Name);

    /// <summary>
    /// Takes an object of an interface.
    /// </summary>
    /// <param name="value"></param>
    public static void useShape(Shape value) => say(value.GetType().Name);

    /// <summary>
    /// Takes an object of a ghost interface, and a number.
    /// </summary>
    /// <param name="text"></param>
    /// <param name="number"></param>
    public static void print(CharSequence text, int number) => say($"{text.__ref} {number}");

    /// <summary>
    /// Takes two objects of a ghost interface, with a number between them.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="number"></param>
    /// <param name="second"></param>
    public static void print(CharSequence first, int number, CharSequence second) => say($"{first.__ref} {number} {second.__ref}");

}
