package ikvm.tests.java.java.security;

import java.security.AccessControlContext;
import java.security.AccessController;
import java.security.Permission;
import java.security.PrivilegedAction;
import java.security.PrivilegedExceptionAction;

import javax.security.auth.Subject;

@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class AccessControllerTests {

    static final Permission LIMIT = new RuntimePermission("limit");

    /**
     * Returns the Subject that the running code acts for. It comes from the DomainCombiner of the current context.
     */
    static Subject currentSubject() {
        return Subject.getSubject(AccessController.getContext());
    }

    /**
     * Returns the context of code that acts for the Subject.
     */
    static AccessControlContext contextOf(Subject subject) {
        return Subject.doAs(subject, new PrivilegedAction<AccessControlContext>() {

            @Override
            public AccessControlContext run() {
                return AccessController.getContext();
            }

        });
    }

    static void assertSubject(Subject expected, Subject actual) {
        if (expected != actual)
            throw new AssertionError("expected the action to run for " + expected + ", but it ran for " + actual);
    }

    /**
     * An action whose permissions are limited still runs in the context that it is given.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldKeepSubjectOfContextInLimitedAction() throws Throwable {
        Subject subject = new Subject();
        PrivilegedAction<Subject> action = AccessControllerTests::currentSubject;
        assertSubject(subject, AccessController.doPrivileged(action, contextOf(subject), LIMIT));
        assertSubject(null, AccessController.doPrivileged(action, null, LIMIT));
    }

    /**
     * The same for an action that can throw a checked exception. It has a method of its own.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldKeepSubjectOfContextInLimitedExceptionAction() throws Throwable {
        Subject subject = new Subject();
        PrivilegedExceptionAction<Subject> action = AccessControllerTests::currentSubject;
        assertSubject(subject, AccessController.doPrivileged(action, contextOf(subject), LIMIT));
        assertSubject(null, AccessController.doPrivileged(action, null, LIMIT));
    }

}
