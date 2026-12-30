using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;

namespace IKVM.Runtime.Accessors
{

#if FIRST_PASS == false && EXPORTER == false && IMPORTER == false

    /// <summary>
    /// Base class for accessors of class fields.
    /// </summary>
    internal abstract class FieldAccessor
    {

        readonly Type _type;
        readonly string _name;
        FieldInfo _field;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="type"></param>
        /// <param name="name"></param>
        /// <exception cref="ArgumentNullException"></exception>
        protected FieldAccessor(Type type, string name)
        {
            this._type = type ?? throw new ArgumentNullException(nameof(type));
            this._name = name ?? throw new ArgumentNullException(nameof(name));
        }

        /// <summary>
        /// Gets the type which contains the field being accessed.
        /// </summary>
        protected Type Type => _type;

        /// <summary>
        /// Gets the name of the field being accessed.
        /// </summary>
        protected string Name => _name;

        /// <summary>
        /// Gets the field being accessed.
        /// </summary>
        protected FieldInfo Field => AccessorUtil.LazyGet(ref _field, this, static self => self._type.GetField(self._name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)) ?? throw new InternalException($"Could not find field {Type.FullName}.{Name}.");

    }

    /// <summary>
    /// Provides fast access to a field of a given type.
    /// </summary>
    /// <typeparam name="TField"></typeparam>
    internal sealed class FieldAccessor<TField> : FieldAccessor
    {

        /// <summary>
        /// Gets a <see cref="FieldAccessor"/> for the given field on the given type.
        /// </summary>
        /// <param name="location"></param>
        /// <param name="type"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        public static FieldAccessor<TField> LazyGet(ref FieldAccessor<TField> location, Type type, string name)
        {
            return AccessorUtil.LazyGet(ref location, (Type: type, Name: name), static s => new FieldAccessor<TField>(s.Type, s.Name));
        }

        Func<TField> _getter;
        Action<TField> _setter;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="type"></param>
        /// <param name="name"></param>
        public FieldAccessor(Type type, string name) :
            base(type, name)
        {

        }

        /// <summary>
        /// Gets the getter for the field.
        /// </summary>
        Func<TField> Getter => AccessorUtil.LazyGet(ref _getter, this, static self => self.MakeGetter());

        /// <summary>
        /// Gets the setter for the field.
        /// </summary>
        Action<TField> Setter => AccessorUtil.LazyGet(ref _setter, this, static self => self.MakeSetter());

        /// <summary>
        /// Creates a new getter.
        /// </summary>
        /// <returns></returns>
        /// <exception cref="NotImplementedException"></exception>
        Func<TField> MakeGetter()
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            var dm = DynamicMethodUtil.Create($"__<FieldAccessorGet>__{Type.Name.Replace(".", "_")}__{Field.Name}", Type, false, typeof(TField), Array.Empty<Type>());
            var il = JVM.Context.CodeEmitterFactory.Create(dm);

            il.Emit(OpCodes.Ldsfld, Field);
            il.Emit(OpCodes.Ret);
            il.DoEmit();

            return (Func<TField>)dm.CreateDelegate(typeof(Func<TField>));
#endif
        }

        /// <summary>
        /// Creates a new setter.
        /// </summary>
        /// <returns></returns>
        /// <exception cref="NotImplementedException"></exception>
        Action<TField> MakeSetter()
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            var dm = DynamicMethodUtil.Create($"__<FieldAccessorSet>__{Type.Name.Replace(".", "_")}__{Field.Name}", Type, false, typeof(void), new[] { typeof(TField) });
            var il = JVM.Context.CodeEmitterFactory.Create(dm);

            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Stsfld, Field);
            il.Emit(OpCodes.Ret);
            il.DoEmit();

            return (Action<TField>)dm.CreateDelegate(typeof(Action<TField>));
#endif
        }

        /// <summary>
        /// Gets the value of the field.
        /// </summary>
        /// <returns></returns>
        public TField GetValue() => Getter();

        /// <summary>
        /// Sets the value of the field.
        /// </summary>
        /// <param name="value"></param>
        public void SetValue(TField value) => Setter(value);

    }

    /// <summary>
    /// Provides fast access to a field of a given type on the given object type.
    /// </summary>
    /// <typeparam name="TObject"></typeparam>
    /// <typeparam name="TField"></typeparam>
    internal sealed class FieldAccessor<TObject, TField> : FieldAccessor
    {

        delegate TField GetterDelegate(TObject self);
        delegate void SetterDelegate(TObject self, TField value);

        /// <summary>
        /// Gets a <see cref="FieldAccessor"/> for the given field on the given type.
        /// </summary>
        /// <param name="location"></param>
        /// <param name="type"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        public static FieldAccessor<TObject, TField> LazyGet(ref FieldAccessor<TObject, TField> location, Type type, string name)
        {
            return AccessorUtil.LazyGet(ref location, (Type: type, Name: name), static s => new FieldAccessor<TObject, TField>(s.Type, s.Name));
        }

        GetterDelegate _getter;
        SetterDelegate _setter;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="type"></param>
        /// <param name="name"></param>
        public FieldAccessor(Type type, string name) :
            base(type, name)
        {

        }

        /// <summary>
        /// Gets the getter for the field.
        /// </summary>
        GetterDelegate Getter => AccessorUtil.LazyGet(ref _getter, this, static self => self.MakeGetter());

        /// <summary>
        /// Gets the setter for the field.
        /// </summary>
        SetterDelegate Setter => AccessorUtil.LazyGet(ref _setter, this, static self => self.MakeSetter());

        /// <summary>
        /// Creates a new getter.
        /// </summary>
        /// <returns></returns>
        GetterDelegate MakeGetter()
        {
#if FIRST_PASS || IMPORTER || EXPORTER
            throw new NotImplementedException();
#else
            var dm = DynamicMethodUtil.Create($"__<FieldAccessorGet>__{Field.DeclaringType.Name.Replace(".", "_")}__{Field.Name}", Type, false, typeof(TField), new[] { typeof(TObject) });
            var il = JVM.Context.CodeEmitterFactory.Create(dm);

            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, Type);
            il.Emit(OpCodes.Ldfld, Field);
            il.Emit(OpCodes.Ret);
            il.DoEmit();

            return (GetterDelegate)dm.CreateDelegate(typeof(GetterDelegate));
#endif
        }

        /// <summary>
        /// Creates a new setter.
        /// </summary>
        /// <returns></returns>
        SetterDelegate MakeSetter()
        {
#if FIRST_PASS || IMPORTER || EXPORTER
            throw new NotImplementedException();
#else
            var dm = DynamicMethodUtil.Create($"__<FieldAccessorSet>__{Field.DeclaringType.Name.Replace(".", "_")}__{Field.Name}", Type, false, typeof(void), new[] { typeof(TObject), typeof(TField) });
            var il = JVM.Context.CodeEmitterFactory.Create(dm);

            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, Type);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Stfld, Field);
            il.Emit(OpCodes.Ret);
            il.DoEmit();

            return (SetterDelegate)dm.CreateDelegate(typeof(SetterDelegate));
#endif
        }

        /// <summary>
        /// Gets the value of the field.
        /// </summary>
        /// <param name="self"></param>
        /// <returns></returns>
        public TField GetValue(TObject self) => Getter(self);

        /// <summary>
        /// Sets the value of the field.
        /// </summary>
        /// <param name="self"></param>
        /// <param name="value"></param>
        public void SetValue(TObject self, TField value) => Setter(self, value);

    }

#endif

}
