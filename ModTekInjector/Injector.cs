using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ModTekInjector;

internal static class Injector
{
    private const string MODTEK_INIT_TYPE = "ModTek.ModTek";
    private const string MODTEK_INIT_METHOD = "Init";

    private const string GAME_HOOK_TYPE = "BattleTech.Main";
    private const string GAME_HOOK_METHOD = "Start";

    public static void Inject(IAssemblyResolver resolver)
    {
        Console.WriteLine($"Injecting call to {MODTEK_INIT_TYPE}.{MODTEK_INIT_METHOD} from {GAME_HOOK_TYPE}.{GAME_HOOK_METHOD}");

        var game = resolver.Resolve(new AssemblyNameReference("Assembly-CSharp", null), new ReaderParameters { ReadWrite = true });
        var modtek = resolver.Resolve(new AssemblyNameReference("ModTek", null));
        InjectCall(game, modtek);
        PreventMetadataDatabaseAutoInit(game);
    }

    private static void InjectCall(AssemblyDefinition game, AssemblyDefinition modtek)
    {
        // get the methods that we're hooking and injecting
        var hookType = game.MainModule.GetType(GAME_HOOK_TYPE);
        var methods = hookType.Methods;
        var modTekInitMethod = modtek.MainModule.GetType(MODTEK_INIT_TYPE).Methods.Single(x => x.Name == MODTEK_INIT_METHOD);
        var hookMethod = methods.First(x => x.Name == GAME_HOOK_METHOD);

        // if the return type is an iterator -- need to go searching for its MoveNext method which contains the actual code you'll want to inject
        if (hookMethod.ReturnType.Name.Equals("IEnumerator"))
        {
            hookMethod = hookType
                .NestedTypes
                .First(x => x.Name.Contains(GAME_HOOK_METHOD))
                .Methods
                .First(x => x.Name.Equals("MoveNext"));
        }

        // As of BattleTech v1.1 the Start() iterator method of BattleTech.Main has this at the end
        //  ...
        //  Serializer.PrepareSerializer();
        //  this.activate.enabled = true;
        //  yield break;
        //}

        Instruction FindPrepareSerializerCall()
        {
            // we want to inject after the PrepareSerializer call -- so search for that call in the CIL
            foreach (var instruction in hookMethod.Body.Instructions)
            {
                var opcode = instruction.OpCode;
                if (!opcode.Code.Equals(Code.Call))
                {
                    continue;
                }
                if (!opcode.OperandType.Equals(OperandType.InlineMethod))
                {
                    continue;
                }
                var methodReference = (MethodReference)instruction.Operand;
                if (methodReference.Name != "PrepareSerializer")
                {
                    continue;
                }

                return instruction;
            }

            throw new Exception("Couldn't find Serializer.PrepareSerializer");
        }

        var existingInstruction = FindPrepareSerializerCall();
        var modTekInitInstruction = Instruction.Create(
            OpCodes.Call,
            game.MainModule.ImportReference(modTekInitMethod)
        );

        hookMethod.Body.GetILProcessor().InsertAfter(existingInstruction, modTekInitInstruction);
    }

    // skip loading the MDDB implicitly when the MDDB instance is created
    // can now be explicitly loaded using ReloadFromDisk()
    // avoid loading the MDDB unnecessarily twice
    private static void PreventMetadataDatabaseAutoInit(AssemblyDefinition game)
    {
        Console.WriteLine("Move call into Init() from MetadataDatabase ctor into ReloadFromDisk()");

        var type = game.MainModule.GetType("BattleTech.Data.MetadataDatabase");

        var initCall = type.Methods
            .First(m => m.Name == ".ctor")
            .Body.Instructions
            .First(i => i.OpCode == OpCodes.Call && ((MethodReference)i.Operand).Name == "Init");
        var initRef = (MethodReference)initCall.Operand;
        // .ctor: ldarg.0; call Init() -> nop both so stack and exception handler boundaries stay valid
        initCall.OpCode = OpCodes.Nop;
        initCall.Operand = null;
        initCall.Previous.OpCode = OpCodes.Nop;
        initCall.Previous.Operand = null;

        var reloadFromDisk = type.Methods.First(m => m.Name == "ReloadFromDisk");
        var storeInstance = reloadFromDisk.Body.Instructions
            .First(i => i.OpCode == OpCodes.Newobj)
            .Next;
        var instanceField = (FieldReference)storeInstance.Operand;
        var il = reloadFromDisk.Body.GetILProcessor();
        var loadInstance = Instruction.Create(OpCodes.Ldsfld, instanceField);
        il.InsertAfter(storeInstance, loadInstance);
        il.InsertAfter(loadInstance, Instruction.Create(OpCodes.Call, initRef));
    }
}