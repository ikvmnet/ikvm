# IKVM.Java.Tools

The tools that a JDK has in `tools.jar`: javac, javadoc, javap, javah, jdeps, rmic, wsgen, wsimport, xjc, schemagen, jarsigner and others.

Add this package, next to `IKVM`, to a program that runs one of them in its own process, such as with `javax.tools.ToolProvider`, or that uses their classes, such as `com.sun.source`. The `IKVM.Image.JDK` package brings it along.
