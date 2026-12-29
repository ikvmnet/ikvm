namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A class with intrinsic methods. The context of the tests replaces their calls if the last argument is a constant.
/// </summary>
public class Unsafe
{

    /// <summary>
    /// Gets a number from an object.
    /// </summary>
    /// <param name="target"></param>
    /// <param name="offset"></param>
    /// <returns></returns>
    public int getInt(object target, long offset) => (int)offset;

    /// <summary>
    /// Gets an object from an array.
    /// </summary>
    /// <param name="array"></param>
    /// <param name="offset"></param>
    /// <returns></returns>
    public object getObject(object array, long offset) => ((object[])array)[offset];

}
