package ikvm.tests.java.ikvm.runtime;

import java.util.function.Function;

import ikvm.runtime.Delegates.PrivilegedActionDelegate;
import ikvm.runtime.Delegates.RunnableDelegate;

/**
 * Creates delegates of types that are written in Java and come from another assembly, the class library.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class DelegatesTests {

    static class Target implements RunnableDelegate.Method {

        int calls;

        public void Invoke() {
            calls++;
        }

    }

    static void checkCreated(Target target, RunnableDelegate delegate) {
        delegate.run();
        delegate.Invoke();
        if (target.calls != 2)
            throw new AssertionError("expected 2 calls, but got " + target.calls);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCreateWithNew() throws Throwable {
        Target target = new Target();
        checkCreated(target, new RunnableDelegate(target));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCreateWithConstructorReference() throws Throwable {
        Function<RunnableDelegate.Method, RunnableDelegate> create = RunnableDelegate::new;
        Target target = new Target();
        checkCreated(target, create.apply(target));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCreateFromLambda() throws Throwable {
        Object result = new Object();
        if (new PrivilegedActionDelegate(() -> result).run() != result)
            throw new AssertionError("expected the result of the lambda");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void cannotCreateWithoutTarget() throws Throwable {
        try {
            new RunnableDelegate(null);
        } catch (NullPointerException e) {
            return;
        }

        throw new AssertionError("expected NullPointerException");
    }

}
