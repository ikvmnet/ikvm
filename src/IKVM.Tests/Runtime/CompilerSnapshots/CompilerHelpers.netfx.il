.method System.Int32 $this::callSite(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
IL_0000: ldarg.0
IL_0001: stloc.0
IL_0002: ldsfld IKVM.Runtime.IndyCallSite`1<IKVM.Runtime.MH`2<System.Int32, System.Int32>> $this/__<>IndyCS0::value
IL_0007: call instance IKVM.Runtime.MH`2<System.Int32, System.Int32> IKVM.Runtime.IndyCallSite`1<IKVM.Runtime.MH`2<System.Int32, System.Int32>>::GetTarget()
IL_000c: ldloc.0
IL_000d: callvirt instance System.Int32 IKVM.Runtime.MH`2<System.Int32, System.Int32>::Invoke(System.Int32)
IL_0012: ret

.method System.Object $this::methodType()
.maxstack 1
.initlocals true
IL_0000: ldsfld java.lang.invoke.MethodType $this/__<>MTC34::value
IL_0005: ret

.method System.Void $this::missing(System.Int32)
.maxstack 1
.initlocals true
IL_0000: ldarg.0
IL_0001: call System.Void $this::__<>MHC(System.Int32)
IL_0006: ret

.method System.Int32 $this::missingField()
.maxstack 1
.initlocals true
IL_0000: call System.Int32 $this::__<>MHC()
IL_0005: ret

.method System.Int32 $this::__<>MHC()
.maxstack 5
.initlocals true
IL_0000: ldsfld IKVM.Runtime.MH`1<System.Int32> $this::__<>invokeCache
IL_0005: brtrue.s IL_002c
IL_0007: ldc.i4 2
IL_000c: ldstr "missing.Missing"
IL_0011: ldstr "f"
IL_0016: ldstr "I"
IL_001b: call ikvm.internal.CallerID $this::__<GetCallerID>()
IL_0020: call IKVM.Runtime.MH`1<System.Int32> IKVM.Runtime.ByteCodeHelper::DynamicBinderMemberLookup<IKVM.Runtime.MH`1<System.Int32>>(System.Int32, System.String, System.String, System.String, ikvm.internal.CallerID)
IL_0025: volatile.
IL_0027: stsfld IKVM.Runtime.MH`1<System.Int32> $this::__<>invokeCache
IL_002c: ldsfld IKVM.Runtime.MH`1<System.Int32> $this::__<>invokeCache
IL_0031: callvirt instance System.Int32 IKVM.Runtime.MH`1<System.Int32>::Invoke()
IL_0036: ret

.method System.Void $this::__<>MHC(System.Int32)
.maxstack 5
.initlocals true
IL_0000: ldsfld IKVM.Runtime.MHV`1<System.Int32> $this::__<>invokeCache
IL_0005: brtrue.s IL_002c
IL_0007: ldc.i4 6
IL_000c: ldstr "missing.Missing"
IL_0011: ldstr "m"
IL_0016: ldstr "(I)V"
IL_001b: call ikvm.internal.CallerID $this::__<GetCallerID>()
IL_0020: call IKVM.Runtime.MHV`1<System.Int32> IKVM.Runtime.ByteCodeHelper::DynamicBinderMemberLookup<IKVM.Runtime.MHV`1<System.Int32>>(System.Int32, System.String, System.String, System.String, ikvm.internal.CallerID)
IL_0025: volatile.
IL_0027: stsfld IKVM.Runtime.MHV`1<System.Int32> $this::__<>invokeCache
IL_002c: ldsfld IKVM.Runtime.MHV`1<System.Int32> $this::__<>invokeCache
IL_0031: ldarg.0
IL_0032: callvirt instance System.Void IKVM.Runtime.MHV`1<System.Int32>::Invoke(System.Int32)
IL_0037: ret

.class __<>IndyCS0
.method void $this/__<>IndyCS0::.cctor()
.maxstack 3
.initlocals true
IL_0000: ldnull
IL_0001: ldftn System.Int32 $this/__<>IndyCS0::BootstrapStub(System.Int32)
IL_0007: newobj instance void IKVM.Runtime.MH`2<System.Int32, System.Int32>::.ctor(System.Object, System.IntPtr)
IL_000c: call IKVM.Runtime.IndyCallSite`1<IKVM.Runtime.MH`2<System.Int32, System.Int32>> IKVM.Runtime.IndyCallSite`1<IKVM.Runtime.MH`2<System.Int32, System.Int32>>::CreateBootstrap(IKVM.Runtime.MH`2<System.Int32, System.Int32>)
IL_0011: stsfld IKVM.Runtime.IndyCallSite`1<IKVM.Runtime.MH`2<System.Int32, System.Int32>> $this/__<>IndyCS0::value
IL_0016: ret

.method System.Int32 $this/__<>IndyCS0::BootstrapStub(System.Int32)
.maxstack 9
.initlocals true
.local [0] java.lang.invoke.CallSite
.local [1] System.Exception
.local [2] System.Boolean
.try IL_0000 to IL_002c catch System.Exception handler IL_002c to IL_0039
IL_0000: call ikvm.internal.CallerID $this::__<GetCallerID>()
IL_0005: call java.lang.invoke.MethodHandles/Lookup java.lang.invoke.MethodHandles::lookup(ikvm.internal.CallerID)
IL_000a: ldstr "target"
IL_000f: call java.lang.invoke.MethodType IKVM.Runtime.ByteCodeHelper::LoadMethodType<IKVM.Runtime.MH`2<System.Int32, System.Int32>>()
IL_0014: ldc.i4 1
IL_0019: stloc.2
IL_001a: call java.lang.invoke.CallSite $this::bootstrap(java.lang.invoke.MethodHandles/Lookup, System.String, java.lang.invoke.MethodType)
IL_001f: isinst java.lang.invoke.CallSite
IL_0024: stloc.0
IL_0025: leave.s IL_003b
IL_0027: leave IL_0039
IL_002c: stloc.1
IL_002d: ldloc.2
IL_002e: brtrue.s IL_0032
IL_0030: rethrow
IL_0032: leave.s IL_003b
IL_0034: leave IL_0039
IL_0039: br.s IL_0039
IL_003b: ldsflda IKVM.Runtime.IndyCallSite`1<IKVM.Runtime.MH`2<System.Int32, System.Int32>> $this/__<>IndyCS0::value
IL_0040: ldloc.0
IL_0041: ldloc.1
IL_0042: call System.Void IKVM.Runtime.ByteCodeHelper::LinkIndyCallSite<IKVM.Runtime.MH`2<System.Int32, System.Int32>>(IKVM.Runtime.IndyCallSite`1<IKVM.Runtime.MH`2<System.Int32, System.Int32>>&, java.lang.invoke.CallSite, System.Exception)
IL_0047: ldsfld IKVM.Runtime.IndyCallSite`1<IKVM.Runtime.MH`2<System.Int32, System.Int32>> $this/__<>IndyCS0::value
IL_004c: call instance IKVM.Runtime.MH`2<System.Int32, System.Int32> IKVM.Runtime.IndyCallSite`1<IKVM.Runtime.MH`2<System.Int32, System.Int32>>::GetTarget()
IL_0051: ldarg.0
IL_0052: callvirt instance System.Int32 IKVM.Runtime.MH`2<System.Int32, System.Int32>::Invoke(System.Int32)
IL_0057: ret

.class __<CallerID>
.method instance void $this/__<CallerID>::.ctor()
.maxstack 2
.initlocals true
IL_0000: ldarg.0
IL_0001: call instance void ikvm.internal.CallerID::.ctor()
IL_0006: ret

.class __<>MTC34
.method void $this/__<>MTC34::.cctor()
.maxstack 1
.initlocals true
IL_0000: call java.lang.invoke.MethodType IKVM.Runtime.ByteCodeHelper::LoadMethodType<IKVM.Runtime.MHV`1<System.Int32>>()
IL_0005: stsfld java.lang.invoke.MethodType $this/__<>MTC34::value
IL_000a: ret

