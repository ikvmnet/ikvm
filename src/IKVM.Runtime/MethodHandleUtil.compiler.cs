using System;
using System.Collections.Generic;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime
{

    partial class MethodHandleUtil
    {

        internal void EmitCallDelegateInvokeMethod(CodeEmitter ilgen, Type delegateType)
        {
            foreach (var constructor in GetPackedArgsConstructors(delegateType))
                ilgen.Emit(OpCodes.Newobj, constructor);

            ilgen.Emit(OpCodes.Callvirt, GetDelegateInvokeMethod(delegateType));
        }

        /// <summary>
        /// Gets the constructors of the containers that a delegate type takes its last arguments in, in the order in which
        /// they are called. There are none if it takes every argument itself.
        /// </summary>
        /// <param name="delegateType"></param>
        /// <returns></returns>
        internal ConstructorInfo[] GetPackedArgsConstructors(Type delegateType)
        {
            if (delegateType.IsGenericType == false)
                return [];

            // the container is the last parameter, which only the return type follows
            // MONOBUG we don't look at the invoke method directly here, because Mono doesn't support GetParameters() on a builder instantiation
            var typeArgs = delegateType.GetGenericArguments();
            var container = typeArgs[typeArgs.Length - 1];
            if (typeArgs.Length > 2 && IsPackedArgsContainer(container) == false)
                container = typeArgs[typeArgs.Length - 2];

            // a container can hold another one, which has to be created first
            var constructors = new Stack<ConstructorInfo>();
            for (; IsPackedArgsContainer(container); container = container.GetGenericArguments()[MaxArity - 1])
                constructors.Push(GetDelegateOrPackedArgsConstructor(container));

            return constructors.ToArray();
        }

        internal MethodInfo GetDelegateInvokeMethod(Type delegateType)
        {
            if (ReflectUtil.ContainsTypeBuilder(delegateType))
            {
                return TypeBuilder.GetMethod(delegateType, delegateType.GetGenericTypeDefinition().GetMethod("Invoke"));
            }
            else
            {
                return delegateType.GetMethod("Invoke");
            }
        }

        internal ConstructorInfo GetDelegateConstructor(Type delegateType)
        {
            return GetDelegateOrPackedArgsConstructor(delegateType);
        }

        private ConstructorInfo GetDelegateOrPackedArgsConstructor(Type type)
        {
            if (ReflectUtil.ContainsTypeBuilder(type))
            {
                return TypeBuilder.GetConstructor(type, type.GetGenericTypeDefinition().GetConstructors()[0]);
            }
            else
            {
                return type.GetConstructors()[0];
            }
        }

        // for delegate types used for "ldc <MethodType>" we don't want ghost arrays to be erased
        internal Type CreateDelegateTypeForLoadConstant(RuntimeJavaType[] args, RuntimeJavaType ret)
        {
            Type[] typeArgs = new Type[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                typeArgs[i] = TypeWrapperToTypeForLoadConstant(args[i]);
            }
            return CreateDelegateType(typeArgs, TypeWrapperToTypeForLoadConstant(ret));
        }

        private Type TypeWrapperToTypeForLoadConstant(RuntimeJavaType tw)
        {
            if (tw.IsGhostArray)
            {
                int dims = tw.ArrayRank;
                while (tw.IsArray)
                {
                    tw = tw.ElementTypeWrapper;
                }
                return RuntimeArrayJavaType.MakeArrayType(tw.TypeAsSignatureType, dims);
            }
            else
            {
                return tw.TypeAsSignatureType;
            }
        }

    }

}
