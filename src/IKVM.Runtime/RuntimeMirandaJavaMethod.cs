/*
  Copyright (C) 2002-2014 Jeroen Frijters

  This software is provided 'as-is', without any express or implied
  warranty.  In no event will the authors be held liable for any damages
  arising from the use of this software.

  Permission is granted to anyone to use this software for any purpose,
  including commercial applications, and to alter it and redistribute it
  freely, subject to the following restrictions:

  1. The origin of this software must not be misrepresented; you must not
     claim that you wrote the original software. If you use this software
     in a product, an acknowledgment in the product documentation would be
     appreciated but is not required.
  2. Altered source versions must be plainly marked as such, and must not be
     misrepresented as being the original software.
  3. This notice may not be removed or altered from any source distribution.

  Jeroen Frijters
  jeroen@frijters.net
  
*/
using IKVM.Attributes;

#if IMPORTER || EXPORTER
using IKVM.Reflection.Emit;
#else
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime
{

    abstract class RuntimeMirandaJavaMethod : RuntimeSmartJavaMethod
    {

        sealed class AbstractMirandaMethodWrapper : RuntimeMirandaJavaMethod
        {

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            /// <param name="declaringType"></param>
            /// <param name="ifmethod"></param>
            internal AbstractMirandaMethodWrapper(RuntimeJavaType declaringType, RuntimeJavaMethod ifmethod) :
                base(declaringType, ifmethod, Modifiers.Public | Modifiers.Abstract)
            {

            }

        }

        sealed class DefaultMirandaMethodWrapper : RuntimeMirandaJavaMethod
        {

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            /// <param name="declaringType"></param>
            /// <param name="ifmethod"></param>
            internal DefaultMirandaMethodWrapper(RuntimeJavaType declaringType, RuntimeJavaMethod ifmethod) :
                base(declaringType, ifmethod, Modifiers.Public)
            {

            }

        }

        sealed class ErrorMirandaMethodWrapper : RuntimeMirandaJavaMethod
        {

            string error;

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            /// <param name="declaringType"></param>
            /// <param name="ifmethod"></param>
            /// <param name="error"></param>
            internal ErrorMirandaMethodWrapper(RuntimeJavaType declaringType, RuntimeJavaMethod ifmethod, string error) :
                base(declaringType, ifmethod, Modifiers.Public)
            {
                this.error = error;
            }

            protected override RuntimeMirandaJavaMethod AddConflictError(RuntimeJavaMethod mw)
            {
                error += " " + mw.DeclaringType.Name + "." + mw.Name;
                return this;
            }

            internal override string Error
            {
                get { return error; }
            }

        }

        readonly RuntimeJavaMethod ifmethod;

        /// <summary>
        /// Copy of the interface method that is called in its place, or <c>null</c>.
        /// </summary>
        RuntimeJavaMethod copy;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="declaringType"></param>
        /// <param name="ifmethod"></param>
        /// <param name="modifiers"></param>
        RuntimeMirandaJavaMethod(RuntimeJavaType declaringType, RuntimeJavaMethod ifmethod, Modifiers modifiers) :
            base(declaringType, ifmethod.Name, ifmethod.Signature, null, null, null, modifiers, MemberFlags.HideFromReflection | MemberFlags.MirandaMethod)
        {
            this.ifmethod = ifmethod;
        }

        internal static RuntimeMirandaJavaMethod Create(RuntimeJavaType declaringType, RuntimeJavaMethod ifmethod)
        {
            var dmmw = ifmethod as DefaultMirandaMethodWrapper;
            if (dmmw != null)
                return new DefaultMirandaMethodWrapper(declaringType, dmmw.BaseMethod);

            return ifmethod.IsAbstract ? new AbstractMirandaMethodWrapper(declaringType, ifmethod) : new DefaultMirandaMethodWrapper(declaringType, ifmethod);
        }

        /// <summary>
        /// Creates the miranda method that a subclass starts from: it stands for the same interface method as this one.
        /// </summary>
        /// <param name="declaringType"></param>
        /// <returns></returns>
        internal RuntimeMirandaJavaMethod CreateForSubclass(RuntimeJavaType declaringType)
        {
            var method = Create(declaringType, ifmethod);
            method.copy = copy;
            return method;
        }

        /// <summary>
        /// Looks at another interface method with the same name and signature. Returns the miranda method for the one of both that the class inherits.
        /// </summary>
        /// <param name="mw"></param>
        /// <returns></returns>
        internal RuntimeMirandaJavaMethod Update(RuntimeJavaMethod mw)
        {
            if (ifmethod == mw)
            {
                // an interface can be implemented multiple times
                return this;
            }
            else if (mw.IsMirandaMethod)
            {
                // An interface has a copy of each method that it inherits from an interface that isn't public. That method has been looked at before, so its
                // copy doesn't change which one the class inherits. But if they come from an assembly, only the copy in a public interface can be called.
                if (mw is not RuntimeMirandaJavaMethod && !BaseMethod.DeclaringType.IsPublic && mw.DeclaringType.ImplementsInterface(BaseMethod.DeclaringType))
                    copy = mw;

                return this;
            }
            else if (ifmethod.DeclaringType.ImplementsInterface(mw.DeclaringType))
            {
                // we can override a base interface without problems
                return this;
            }
            else if (mw.DeclaringType.ImplementsInterface(ifmethod.DeclaringType))
            {
                return Create(DeclaringType, mw);
            }
            else if (!ifmethod.IsAbstract && !mw.IsAbstract)
            {
                return AddConflictError(mw);
            }
            else if (!ifmethod.IsAbstract && mw.IsAbstract)
            {
                return new ErrorMirandaMethodWrapper(DeclaringType, mw, DeclaringType.Name + "." + Name + Signature);
            }
            else
            {
                return this;
            }
        }

        protected virtual RuntimeMirandaJavaMethod AddConflictError(RuntimeJavaMethod mw)
        {
            return new ErrorMirandaMethodWrapper(DeclaringType, ifmethod, "Conflicting default methods:")
                .AddConflictError(ifmethod)
                .AddConflictError(mw);
        }

        internal bool IsConflictError
        {
            get { return Error != null && Error.StartsWith("Conflicting default methods:"); }
        }

        internal RuntimeJavaMethod BaseMethod
        {
            get { return copy ?? ifmethod; }
        }

        internal virtual string Error
        {
            get { return null; }
        }

#if EMITTERS

        protected override void CallImpl(CodeEmitter ilgen)
        {
            ilgen.Emit(OpCodes.Call, GetMethod(baked: ilgen.IsDynamicMethod));
        }

        protected override void CallvirtImpl(CodeEmitter ilgen)
        {
            ilgen.Emit(OpCodes.Callvirt, GetMethod(baked: ilgen.IsDynamicMethod));
        }

#endif // EMITTERS

    }

}
