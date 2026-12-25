-- Run only in a clean disposable host, with the live plugin already enabled.
-- No process, table, file or pre-existing structure is used as a fixture.
local function verify(readField)
  assert(getStructureCount() == 0, 'Use an empty global structure list')
  local definition = assert(createStructure('SdkInspectionFixture'))
  local listed = false
  local ok, failure = pcall(function()
    local first = assert(definition.addElement())
    first.Name = 'Counter'
    first.Offset = 0
    first.Vartype = vtDword
    local second = assert(definition.addElement())
    second.Name = 'Flag'
    second.Offset = 8
    second.Vartype = vtByte
    definition.addToGlobalStructureList()
    listed = true
    assert(getStructureCount() == 1 and definition.Count == 2, 'Unexpected fixture size')
    for i = 0, definition.Count - 1 do
      local element = definition.getElement(i)
      local expected = string.format('%s.%s offset=%d bytes=%d type=%d',
        definition.Name, element.Name, element.Offset, element.getBytesize(), element.Vartype)
      local observed = readField(0, i)
      assert(observed == expected, 'Unexpected field ' .. i .. ': ' .. tostring(observed))
    end
    assert(readField(0, 2) == 'End', 'Expected end of definition')
    assert(readField(1, 0) == 'NotFound', 'Expected missing structure')
  end)
  if listed then definition.removeFromGlobalStructureList() end
  definition.destroy()
  assert(getStructureCount() == 0, 'Fixture was not released')
  assert(ok, failure)
  return true
end

return verify
