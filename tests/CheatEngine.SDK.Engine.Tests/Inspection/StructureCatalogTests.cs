using CheatEngine.SDK.Engine.Inspection;
using CheatEngine.SDK.Engine.Tests.Support;
using CheatEngine.SDK.Tests.Shared.NativeLua;

namespace CheatEngine.SDK.Engine.Tests.Inspection;

[Trait("Category", "NativeLua")]
public sealed class StructureCatalogTests
{
	[Fact]
	public void Catalog_UsesZeroBasedOrderAndDoesNotResolveNumericNamesOrReadFields()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
			function getStructureCount() return 2 end
			function getStructure(i)
			  assert(math.type(i) == 'integer' and i >= 0 and i < 2)
			  return setmetatable({Name="1", Size=4*i, Count=i}, {__index=function() error("unknown property") end})
			end
			"""u8);
		scope.State.PushInteger(17);
		StructureInfo sentinel = new("old", 2, 1);
		StructureInfo[] list = [sentinel, sentinel, sentinel];
		Assert.Equal(InspectionStatus.DestinationTooSmall, StructureCatalog.TryGetStructures(list.AsSpan(0, 1), out int count));
		Assert.Equal(2, count);
		Assert.Equal(sentinel, list[0]);
		Assert.Equal(InspectionStatus.Success, StructureCatalog.TryGetStructures(list, out count));
		Assert.Equal(2, count);
		Assert.Equal<StructureInfo>([new("1", 0, 0), new("1", 4, 1), sentinel], list);
		Assert.Equal(1, scope.State.Top);
		Assert.Equal(17, EngineTest.ReadInteger(scope.State, -1));
		scope.State.Pop(1);
	}

	[Fact]
	public void Page_CopiesOnlyRequestedElementsAndReturnsMatchingHeader()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
			function getStructureCount() return 1 end
			function getStructure(i)
			  assert(i == 0)
			  return {Name="位置",Size=8,Count=3,getElement=function(j)
			    assert(j == 1 or j == 2)
			    return {Name=j == 1 and "" or "β",Offset=4,Vartype=j == 1 and 2 or 101,getBytesize=function() return 4 end}
			  end}
			end
			"""u8);
		StructureElementInfo sentinel = new("old", 0, 0, 0);
		StructureElementInfo[] fields = [sentinel, sentinel, sentinel];
		Assert.Equal(InspectionStatus.Success, StructureCatalog.TryReadElements(0, 1, fields, out StructureInfo info, out int count));
		Assert.Equal(new StructureInfo("位置", 8, 3), info);
		Assert.Equal(2, count);
		Assert.Equal<StructureElementInfo>([new("", 4, 4, 2), new("β", 4, 4, 101), sentinel], fields);
		Assert.Equal(InspectionStatus.Success, StructureCatalog.TryReadElements(0, 3, fields, out _, out count));
		Assert.Equal(0, count);
		Assert.Equal(InspectionStatus.Success, StructureCatalog.TryReadElements(0, 0, [], out StructureInfo header, out count));
		Assert.Equal(info, header);
		Assert.Equal(0, count);
		Assert.Equal(InspectionStatus.NotFound, StructureCatalog.TryReadElements(0, int.MaxValue, fields, out _, out _));
		Assert.Equal(InspectionStatus.NotFound, StructureCatalog.TryReadElements(1, 0, fields, out _, out _));
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void FieldFailure_DiscardsEarlierElementsAndRestoresStack()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
			local bad={
			  function() return nil end,
			  function() error("failed") end,
			  function() return setmetatable({}, {__index=function() error("getter") end}) end,
			  function() return {Name="bad", Offset=-1, Vartype=1} end,
			  function() return {Name="bad", Offset=0, Vartype=1, getBytesize=function() return "4" end} end,
			  function() return {Name=string.rep("x",4097)} end,
			  function() return {Name=string.char(255)} end,
			  function() return {Name="x\0y"} end
			}
			function getStructureCount() return 1 end
			function getStructure(i)
			  return {Name="S", Size=4, Count=2,getElement=function(j)
			    if j == 1 then return table.remove(bad,1)() end
			    return {Name="good", Offset=0, Vartype=2, getBytesize=function() return 4 end}
			  end}
			end
			"""u8);
		StructureElementInfo sentinel = new("old", 0, 4, 2);
		StructureElementInfo[] fields = [sentinel, sentinel];
		foreach (InspectionStatus expected in new[]
				 {
					 InspectionStatus.NotFound, InspectionStatus.LuaFailure, InspectionStatus.LuaFailure,
					 InspectionStatus.InvalidResult, InspectionStatus.InvalidResult, InspectionStatus.DestinationTooSmall,
					 InspectionStatus.InvalidResult, InspectionStatus.InvalidResult
				 })
		{
			Assert.Equal(expected, StructureCatalog.TryReadElements(0, 0, fields, out StructureInfo header, out int count));
			Assert.Equal(default, header);
			Assert.Equal(0, count);
			Assert.Equal<StructureElementInfo>([sentinel, sentinel], fields);
			Assert.Equal(0, scope.State.Top);
		}
	}

	[Fact]
	public void Page_CountsUtf8BytesAcrossTheHeaderAndAllFieldsBeforePublishing()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		EngineTest.Run(scope.State, """
			local name = string.rep('β', 2048)
			function getStructureCount() return 1 end
			function getStructure()
			  return {Name=name, Size=1024, Count=1024, getElement=function(i)
			    return {Name=i == 1023 and 'x' or name, Offset=i, Vartype=0, getBytesize=function() return 1 end}
			  end}
			end
			"""u8);

		// Header plus 1,023 fields fit exactly. One more byte must fail the entire page.
		StructureElementInfo[] fields = new StructureElementInfo[1024];
		Assert.Equal(InspectionStatus.Success, StructureCatalog.TryReadElements(0, 0, fields.AsSpan(0, 1023),
			out StructureInfo header, out int count));
		Assert.Equal(1023, count);
		Assert.Equal(2048, header.Name.Length);
		Assert.Equal(1022, fields[1022].Offset);
		StructureElementInfo sentinel = new("old", 0, 4, 2);
		Array.Fill(fields, sentinel);
		Assert.Equal(InspectionStatus.DestinationTooSmall, StructureCatalog.TryReadElements(0, 0, fields,
			out header, out count));
		Assert.Equal(default, header);
		Assert.Equal(0, count);
		Assert.All(fields, field => Assert.Equal(sentinel, field));
		Assert.Equal(0, scope.State.Top);

		Assert.Equal(InspectionStatus.Success, StructureCatalog.TryReadElements(0, 1023, fields,
			out _, out count));
		Assert.Equal(1, count);
		Assert.Equal("x", fields[0].Name);
		Assert.Equal(sentinel, fields[1]);
	}

	[Fact]
	public void Page_ValidatesIndicesAndRefusesCallsOutsideAnActivation()
	{
		Assert.Throws<ArgumentOutOfRangeException>("structureIndex",
			() => StructureCatalog.TryReadElements(-1, 0, [], out _, out _));
		Assert.Throws<ArgumentOutOfRangeException>("startIndex",
			() => StructureCatalog.TryReadElements(0, -1, [], out _, out _));
		Assert.Throws<InvalidOperationException>(() => StructureCatalog.TryReadElements(0, 0, [], out _, out _));
		Assert.Throws<InvalidOperationException>(() => StructureCatalog.TryGetStructures([], out _));
	}

	[Fact]
	public void Catalog_RejectsMalformedCountsAndDoesNotReadMissingGlobalsAsEmpty()
	{
		EngineTest.RequireNativeLua();
		using NativeLuaState lua = new();
		using HostScope scope = new(lua);
		Assert.Equal(InspectionStatus.GlobalUnavailable, StructureCatalog.TryGetStructures([], out _));
		EngineTest.Run(scope.State, """
			local counts={0,-1,1.5,2147483648,1}
			function getStructureCount() return table.remove(counts,1) end
			"""u8);
		Assert.Equal(InspectionStatus.Success, StructureCatalog.TryGetStructures([], out int count));
		Assert.Equal(0, count);
		StructureInfo[] list = new StructureInfo[1];
		for (int i = 0; i < 3; i++)
		{
			Assert.Equal(InspectionStatus.InvalidResult, StructureCatalog.TryGetStructures(list, out count));
			Assert.Equal(0, count);
		}

		Assert.Equal(InspectionStatus.GlobalUnavailable, StructureCatalog.TryGetStructures(list, out _));
		Assert.Equal(0, scope.State.Top);
	}

	[Fact]
	public void Catalog_DoesNotRetainOldObjectsAcrossActivationsOrDispatchOnWorkerThreads()
	{
		EngineTest.RequireNativeLua();
		foreach (int size in new[] { 1, 2 })
		{
			using NativeLuaState lua = new();
			using HostScope scope = new(lua);
			EngineTest.Run(scope.State, size == 1
				? "function getStructureCount() return 1 end function getStructure(i) return {Name='S', Size=1, Count=0} end"u8
				: "function getStructureCount() return 1 end function getStructure(i) return {Name='S', Size=2, Count=0} end"u8);
			Assert.IsType<InvalidOperationException>(EngineTest.RunOnWorker(() => StructureCatalog.TryGetStructures([], out _)));
			Assert.Equal(InspectionStatus.Success, StructureCatalog.TryReadElements(0, 0, [], out StructureInfo header, out _));
			Assert.Equal(size, header.Size);
		}
	}
}
