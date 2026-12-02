#!/usr/bin/env node
/**
 * Copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

// @ts-check

// The .NET port of utils/generate_channels.js in microsoft/playwright. It reads the same
// protocol and writes the same four things, as C#:
//
//   upstream                                          src/Playwright/Impl/Protocol/Generated/
//   packages/protocol/src/structs.d.ts                Structs.cs
//   packages/playwright-core/src/client/channels.d.ts Channels.cs
//   packages/protocol/src/validator.ts                Validator.cs
//   packages/isomorphic/protocolMetainfo.ts           ProtocolMetainfo.cs
//
// The functions keep the names and the shape of the upstream script, so that a change
// there is easy to carry over. Where TypeScript has a structural type, C# needs a class
// with a name; "C# only" comments mark what that adds.

const fs = require('fs');
const path = require('path');

// The protocol stays in microsoft/playwright, with the module that loads it. That module
// needs the dependencies of the checkout, so run `npm ci` there first.
if (process.argv.length < 4) {
  console.error(`Usage: node ${path.relative(process.cwd(), __filename)} <microsoft/playwright checkout> <output directory>`);
  console.error('For example: node utils/generate_dotnet_channels.js .upstream src/Playwright');
  process.exit(1);
}
const upstreamDir = path.resolve(process.argv[2]);
const outputDir = path.join(process.argv[3], 'Impl', 'Protocol', 'Generated');

const channels = new Map();
const mixins = new Map();

// C# only: the classes declared so far, by name, to catch two different types with one name.
const declared = new Map();

function raise(item) {
  throw new Error('Invalid item: ' + JSON.stringify(item, null, 2));
}

function titleCase(name) {
  return name[0].toUpperCase() + name.substring(1);
}

function quote(value) {
  return JSON.stringify(`${value}`);
}

function enumComment(literals) {
  return literals.map(literal => `'${literal}'`).join(' | ');
}

function mixinInterfaceName(name) {
  return `I${name}Mixin`;
}

/**
 * @typedef {{ cs: string, scheme: string, optional: boolean, comment?: string }} Type
 *   cs - the C# type, without the "?" of an optional one.
 *   comment - the TypeScript type of an enum, which is a string in C#.
 * @typedef {{ name: string, cs: string, optional: boolean, comment?: string }} Member
 * @typedef {string[] | null} Sink
 *   Where the classes of inline objects go. Null inside a mixin: its classes are written once, with the mixin.
 */

/**
 * @param {any} type
 * @param {string} indent
 * @param {string} name C# only: the name of the class, when the type is an inline object.
 * @param {Sink} sink
 * @returns {Type}
 */
function inlineType(type, indent, name, sink) {
  if (typeof type === 'string') {
    const optional = type.endsWith('?');
    if (optional)
      type = type.substring(0, type.length - 1);
    if (type === 'binary')
      return { cs: 'byte[]', scheme: 'TBinary', optional };
    if (type === 'json')
      return { cs: 'object', scheme: 'TAny', optional };
    if (type === 'string')
      return { cs: 'string', scheme: 'TString', optional };
    if (type === 'boolean')
      return { cs: 'bool', scheme: 'TBoolean', optional };
    // C# only: tUndefined upstream. The protocol has no property of this type.
    if (type === 'undefined')
      throw new Error('"undefined" has no C# type');
    if (type === 'number')
      throw new Error('Use "int" or "float" instead of "number" in protocol.yml');
    if (type === 'int')
      return { cs: 'int', scheme: 'TInt', optional };
    if (type === 'float')
      return { cs: 'double', scheme: 'TFloat', optional };
    if (channels.has(type)) {
      let derived = derivedClasses.get(type) || [];
      derived = [...derived, type];
      return { cs: `${type}Channel`, scheme: `TChannel([${derived.map(c => quote(c)).join(', ')}])`, optional };
    }
    if (type === 'Channel')
      return { cs: `Channel`, scheme: `TChannel("*")`, optional };
    const item = protocol[type];
    if (item?.type === 'enum')
      return { cs: 'string', scheme: `TType(${quote(type)})`, optional, comment: `${type}: ${enumComment(item.literals)}` };
    if (item?.type !== 'object')
      throw new Error(`Unknown type "${type}" in protocol.yml`);
    return { cs: type, scheme: `TType(${quote(type)})`, optional };
  }
  if (type.type.startsWith('array')) {
    const optional = type.type.endsWith('?');
    const inner = inlineType(type.items, indent, name, sink);
    return {
      cs: `List<${inner.cs}>`,
      scheme: `TArray<${inner.cs}>(${inner.scheme})`,
      optional,
      comment: inner.comment ? `(${inner.comment})[]` : undefined,
    };
  }
  if (type.type.startsWith('enum')) {
    const optional = type.type.endsWith('?');
    return {
      cs: 'string',
      scheme: `TEnum([${type.literals.map(literal => quote(literal)).join(', ')}])`,
      optional,
      comment: enumComment(type.literals),
    };
  }
  if (type.type.startsWith('object')) {
    const optional = type.type.endsWith('?');
    const inner = objectType(type.properties, indent, name, sink);
    return { cs: name, scheme: inner.scheme, optional };
  }
  raise(type);
}

/**
 * @param {any} properties
 * @param {string} indent
 * @param {string} parentName C# only: an inline object is a class, named after its parent and its property.
 * @param {Sink} sink
 * @returns {{ members: Member[], required: string[], optional: string[], interfaces: string[] }}
 */
function properties(properties, indent, parentName, sink) {
  /** @type {Member[]} */
  const members = [];
  const required = [];
  const optional = [];
  const interfaces = [];
  const visitProperties = (props, parentName, sink) => {
    for (const [name, value] of Object.entries(props)) {
      if (name.startsWith('$mixin')) {
        // C# only: the class implements the interface of the mixin, and shares the classes of its inline objects.
        interfaces.push(mixinInterfaceName(value));
        visitProperties(mixins.get(value).properties, value, null);
        continue;
      }
      const inner = inlineType(value, indent, parentName + titleCase(name), sink);
      // C# only: "any" can be null, so a property of that type is not required.
      members.push({ name, cs: inner.cs, optional: inner.optional || inner.cs === 'object', comment: inner.comment });
      (inner.optional ? optional : required).push(`${indent}(${quote(name)}, ${inner.scheme}),`);
    }
  };
  visitProperties(properties, parentName, sink);
  return { members, required, optional, interfaces };
}

/**
 * @param {any} props
 * @param {string} indent
 * @param {string} name C# only: the name of the class.
 * @param {Sink} sink
 * @returns {{ members: Member[], scheme: string }}
 */
function objectType(props, indent, name, sink) {
  const inner = properties(props, indent + '    ', name, sink);
  const hasRequired = writeClass(sink, name, inner.members, { interfaces: inner.interfaces });
  return { members: inner.members, scheme: objectScheme(inner, indent, name, hasRequired) };
}

/**
 * Generates TObject(factory, required, optional). The last argument is omitted when there are no optional fields.
 * C# only: the validator makes the object that comes from the wire. A class with
 * required members has a constructor for that, see writeClass().
 *
 * @param {{ required: string[], optional: string[] }} inner
 * @param {string} indent
 * @param {string} name
 * @param {boolean} hasRequired
 */
function objectScheme(inner, indent, name, hasRequired) {
  const factory = hasRequired ? `w => new ${name}(w)` : `_ => new ${name}()`;
  const fields = list => list.length ? `[\n${list.join('\n')}\n${indent}]` : `[]`;
  if (!inner.optional.length)
    return `TObject(${factory}, ${fields(inner.required)})`;
  return `TObject(${factory}, ${fields(inner.required)}, ${fields(inner.optional)})`;
}

function memberName(className, member) {
  const name = titleCase(member.name);
  if (!/^[A-Za-z_][A-Za-z0-9_]*$/.test(name))
    throw new Error(`"${member.name}" of ${className} is not a C# identifier`);
  if (name === className)
    throw new Error(`"${member.name}" of ${className} has the name of its class`);
  return name;
}

function memberType(member) {
  return member.cs + (member.optional ? '?' : '');
}

/**
 * @param {string} typeName
 * @param {Member} member
 * @param {{ ofInterface?: boolean }=} options
 */
function memberDeclaration(typeName, member, options = {}) {
  const lines = [];
  if (member.comment)
    lines.push(`    // ${member.comment}`);
  const modifiers = options.ofInterface ? '' : `public ${member.optional ? '' : 'required '}`;
  lines.push(`    ${modifiers}${memberType(member)} ${memberName(typeName, member)} { get; set; }`);
  return lines;
}

/**
 * C# only: the class of an object type.
 *
 * - A property that is not optional is "required", so that the compiler rejects an object
 *   initializer without it, as TypeScript does. The validator cannot write an object
 *   initializer, so such a class has a constructor that takes FromWire.
 * - The indexer of IProtocolObject reads and writes a property by its name on the wire.
 *   That is how the validator walks an object.
 *
 * @param {Sink} sink
 * @param {string} name
 * @param {Member[]} members
 * @param {{ base?: string, interfaces?: string[] }} options
 * @returns {boolean} whether the class has required members.
 */
function writeClass(sink, name, members, options) {
  if (options.base && !declared.has(options.base))
    throw new Error(`${name} extends ${options.base}, which is declared after it`);
  const baseRequired = options.base ? declared.get(options.base).hasRequired : false;
  const hasRequired = baseRequired || members.some(member => !member.optional);
  const signature = JSON.stringify({ members, options });
  if (declared.has(name)) {
    if (declared.get(name).signature !== signature)
      throw new Error(`Two different types are named ${name}`);
    return hasRequired;
  }
  if (!sink)
    throw new Error(`${name} is used before it is declared`);
  declared.set(name, { signature, hasRequired });
  if (options.base && members.length)
    throw new Error(`${name} cannot both extend ${options.base} and have properties`);

  const bases = [options.base || 'IProtocolObject', ...(options.interfaces || [])];
  const lines = [];
  lines.push(`internal class ${name} : ${bases.join(', ')}`);
  lines.push(`{`);
  if (hasRequired) {
    lines.push(`    public ${name}() { }`);
    lines.push(``);
    lines.push(`    [SetsRequiredMembers]`);
    lines.push(`    internal ${name}(FromWire wire)${options.base ? ' : base(wire)' : ''} { }`);
    lines.push(``);
  }
  for (const member of members) {
    lines.push(...memberDeclaration(name, member));
    lines.push(``);
  }
  if (!options.base) {
    if (!members.length) {
      lines.push(`    object? IProtocolObject.this[string key]`);
      lines.push(`    {`);
      lines.push(`        get => null;`);
      lines.push(`        set { }`);
      lines.push(`    }`);
    } else {
      lines.push(`    object? IProtocolObject.this[string key]`);
      lines.push(`    {`);
      lines.push(`        get => key switch`);
      lines.push(`        {`);
      for (const member of members)
        lines.push(`            ${quote(member.name)} => ${memberName(name, member)},`);
      lines.push(`            _ => null,`);
      lines.push(`        };`);
      lines.push(`        set`);
      lines.push(`        {`);
      lines.push(`            switch (key)`);
      lines.push(`            {`);
      for (const member of members) {
        const cast = member.cs === 'object' ? 'value' : `(${memberType(member)})value${member.optional ? '' : '!'}`;
        lines.push(`                case ${quote(member.name)}: ${memberName(name, member)} = ${cast}; break;`);
      }
      lines.push(`            }`);
      lines.push(`        }`);
      lines.push(`    }`);
    }
  } else {
    // Drop the blank line after the last member.
    while (lines[lines.length - 1] === '')
      lines.pop();
  }
  lines.push(`}`);
  lines.push(``);
  sink.push(lines.join('\n'));
  return hasRequired;
}

/**
 * C# only: the interface of a mixin, with the classes of its inline objects. TypeScript
 * copies the properties of a mixin into every object that includes it, and code that
 * fills such objects relies on structural typing. The interface stands in for that.
 *
 * @param {string} name
 * @param {any} mixin
 * @param {string[]} sink
 */
function writeMixin(name, mixin, sink) {
  const interfaceName = mixinInterfaceName(name);
  const classes = [];
  const inner = properties(mixin.properties, '', name, classes);
  const lines = [];
  lines.push(`internal interface ${interfaceName}${inner.interfaces.length ? ' : ' + inner.interfaces.join(', ') : ''}`);
  lines.push(`{`);
  // The properties of a mixin that this one includes are declared by its interface.
  const own = properties(Object.fromEntries(Object.entries(mixin.properties).filter(([key]) => !key.startsWith('$mixin'))), '', name, null);
  for (const member of own.members) {
    lines.push(...memberDeclaration(interfaceName, member, { ofInterface: true }));
    lines.push(``);
  }
  while (lines[lines.length - 1] === '')
    lines.pop();
  lines.push(`}`);
  lines.push(``);
  sink.push(lines.join('\n'));
  sink.push(...classes);
}

const COPYRIGHT_HEADER = `/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and / or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in all
 * copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
 * SOFTWARE.
 */
`;

/**
 * @param {string} upstreamFile
 * @param {string[]} usings
 * @param {{ classes?: boolean }=} options
 */
function fileHeader(upstreamFile, usings, options = {}) {
  return `${COPYRIGHT_HEADER}
// <auto-generated/>
// This file is generated by ${path.basename(__filename)}, do not edit manually.
// It is the .NET port of ${upstreamFile} in microsoft/playwright.

#nullable enable
${options.classes ? `
// The constructor that takes FromWire leaves the required properties to the validator,
// which sets each of them or throws.
#pragma warning disable CS8618
` : ''}
${usings.map(u => `using ${u};`).join('\n')}

namespace Microsoft.Playwright.Protocol;
`;
}

const protocol = require(path.join(upstreamDir, 'utils', 'protocol_spec')).loadProtocol();

const validator_cs = [];
// C# only: the scheme is filled by one method per protocol type. A single method for
// the whole scheme would be too large for the JIT to compile quickly.
let schemeMethod = [];
const schemeMethods = [];

function addScheme(name, s) {
  schemeMethod.push(`        Scheme[${quote(name)}] = ${s.split('\n').join('\n        ')};`);
}

function flushScheme(name) {
  if (!schemeMethod.length)
    return;
  schemeMethods.push(name);
  validator_cs.push(`    private static void ${name}Scheme()`);
  validator_cs.push(`    {`);
  validator_cs.push(...schemeMethod);
  validator_cs.push(`    }`);
  validator_cs.push(``);
  schemeMethod = [];
}

const methodMetainfo = [];

for (const [name, value] of Object.entries(protocol)) {
  if (value.type === 'interface')
    channels.set(name, value);
  if (value.type === 'mixin')
    mixins.set(name, value);
}

const derivedClasses = new Map();
for (const [name, item] of Object.entries(protocol)) {
  if (item.type === 'interface' && item.extends) {
    let items = derivedClasses.get(item.extends);
    if (!items) {
      items = [];
      derivedClasses.set(item.extends, items);
    }
    items.push(name);
  }
}

// Struct types (objects and enums) are identical for the client and the server, so
// upstream generates them once into a shared structs.d.ts file. An enum is a string in C#.
// C# only: the schemes of the structs and of the enums are added here, where upstream adds
// them at the end of the loop of generateChannels().
function generateStructs() {
  const structs_cs = [fileHeader('packages/protocol/src/structs.d.ts', ['System.Collections.Generic', 'System.Diagnostics.CodeAnalysis'], { classes: true })];
  // C# only: the mixins go first, because a class cannot be declared twice.
  for (const [name, item] of Object.entries(protocol)) {
    if (item.type === 'mixin')
      writeMixin(name, item, structs_cs);
  }
  for (const [name, item] of Object.entries(protocol)) {
    if (item.type === 'object') {
      const classes = [];
      const inner = objectType(item.properties, '', name, classes);
      // The class of the struct goes before the classes of its inline objects.
      structs_cs.push(classes.pop(), ...classes);
      addScheme(name, inner.scheme);
      flushScheme(name);
    } else if (item.type === 'enum') {
      addScheme(name, `TEnum([${item.literals.map(literal => quote(literal)).join(', ')}])`);
      flushScheme(name);
    }
  }
  return structs_cs;
}

function generateChannels() {
  const channels_cs = [fileHeader('packages/playwright-core/src/client/channels.d.ts', ['System', 'System.Collections.Generic', 'System.Diagnostics.CodeAnalysis', 'System.Threading', 'System.Threading.Tasks'], { classes: true })];
  channels_cs.push(`internal class TimeoutOptions
{
    public required CancellationToken? Signal { get; set; }

    public required double Timeout { get; set; }
}
`);

  for (const [name, item] of Object.entries(protocol)) {
    if (item.type !== 'interface')
      continue;
    const channelName = name;
    channels_cs.push(`// ----------- ${channelName} -----------`);
    // The classes of this channel: the initializer, the events, the params and the results.
    const cs_types = [];
    const typeWithInlines = (props, typeName) => {
      const classes = [];
      const result = objectType(props, '', typeName, classes);
      // The class goes before the classes of its inline objects.
      cs_types.push(classes.pop(), ...classes);
      return result;
    };

    const initializerName = channelName + 'Initializer';
    let ancestor = item;
    while (!ancestor.initializer) {
      if (!ancestor.extends)
        break;
      ancestor = channels.get(ancestor.extends);
    }
    let init;
    if (ancestor !== item && ancestor.initializer) {
      // Upstream validates the initializer of ElementHandle with the scheme of JSHandle,
      // and its class reads JSHandleInitializer. In C# the initializer extends for that.
      const ancestorName = [...channels].find(([, value]) => value === ancestor)[0] + 'Initializer';
      const ancestorInit = properties(ancestor.initializer, '    ', ancestorName, null);
      const hasRequired = writeClass(cs_types, initializerName, [], { base: ancestorName });
      init = { scheme: objectScheme(ancestorInit, '', initializerName, hasRequired) };
    } else {
      init = typeWithInlines(item.initializer || {}, initializerName);
    }
    channels_cs.push(...cs_types.splice(0));
    addScheme(initializerName, ancestor.initializer ? init.scheme : `TOptional(${init.scheme})`);

    // C# only: the members of the Channel class, which a method or an event cannot be named after.
    const reserved = name => {
      if (['CallAsync', 'Emit'].includes(name))
        throw new Error(`${channelName}.${name} has the name of a member of Channel`);
      return name;
    };
    const events_cs = [];
    const emit_cs = [];
    for (let [eventName, event] of Object.entries(item.events || {})) {
      if (event === null)
        event = {};
      const paramsName = `${channelName}${titleCase(eventName)}Event`;
      const parameters = typeWithInlines(event.parameters || {}, paramsName);
      events_cs.push(`    public event Action<${paramsName}>? ${reserved(titleCase(eventName))};`);
      events_cs.push(``);
      // The validator of an event without parameters lets "undefined" through.
      const argument = event.parameters ? `(${paramsName})@params!` : `(${paramsName}?)@params ?? new ${paramsName}()`;
      emit_cs.push(`            case ${quote(eventName)}: ${titleCase(eventName)}?.Invoke(${argument}); break;`);
      addScheme(paramsName, event.parameters ? parameters.scheme : `TOptional(${parameters.scheme})`);
      for (const derived of derivedClasses.get(channelName) || [])
        addScheme(`${derived}${titleCase(eventName)}Event`, `TType(${quote(paramsName)})`);
    }

    const methods_cs = [];
    for (let [methodName, method] of Object.entries(item.commands || {})) {
      if (method === null)
        method = {};

      for (const className of [name, ...(derivedClasses.get(name) || [])]) {
        // C# only: the checks of protocol.yml that upstream has here ("must have a title", ...)
        // are not repeated: upstream ran them on this protocol.
        const props = [];
        if (method.internal)
          props.push(`Internal = ${method.internal}`);
        if (method.title)
          props.push(`Title = ${quote(method.title)}`);
        if (method.subtitle)
          props.push(`Subtitle = ${quote(method.subtitle)}`);
        if (method.renderParams)
          props.push(`RenderParams = [${method.renderParams.map(entry => quote(entry)).join(', ')}]`);
        if (method.flags?.slowMo)
          props.push(`SlowMo = ${method.flags.slowMo}`);
        if (method.flags?.snapshot)
          props.push(`Snapshot = ${method.flags.snapshot}`);
        if (method.flags?.pause)
          props.push(`Pause = ${method.flags.pause}`);
        if (method.flags?.input)
          props.push(`Input = ${method.flags.input}`);
        if (method.flags?.isAutoWaiting)
          props.push(`IsAutoWaiting = ${method.flags.isAutoWaiting}`);
        if (method.group)
          props.push(`Group = ${quote(method.group)}`);
        methodMetainfo.push(`[${quote(className + '.' + methodName)}] = new() { ${props.join(', ')} },`);
      }

      // Upstream also has ${channelName}${titleCase(methodName)}Options, the optional
      // parameters, for methods that spread the options of the API into the params.
      // The options of the .NET API are classes of their own, so there is nothing to spread.
      const paramsName = `${channelName}${titleCase(methodName)}Params`;
      const parameters = typeWithInlines(method.parameters || {}, paramsName);
      addScheme(paramsName, method.parameters ? parameters.scheme : `TOptional(${parameters.scheme})`);
      for (const derived of derivedClasses.get(channelName) || [])
        addScheme(`${derived}${titleCase(methodName)}Params`, `TType(${quote(paramsName)})`);

      // A method without "returns" resolves to void upstream, and returns a plain Task here.
      const resultName = `${channelName}${titleCase(methodName)}Result`;
      if (method.returns) {
        const returns = typeWithInlines(method.returns, resultName);
        addScheme(resultName, returns.scheme);
      } else {
        addScheme(resultName, `TOptional(TObject([]))`);
      }
      for (const derived of derivedClasses.get(channelName) || [])
        addScheme(`${derived}${titleCase(methodName)}Result`, `TType(${quote(resultName)})`);

      if (method.errorDetails) {
        const errorDetailsName = `${channelName}${titleCase(methodName)}ErrorDetails`;
        const details = typeWithInlines(method.errorDetails, errorDetailsName);
        addScheme(errorDetailsName, details.scheme);
        for (const derived of derivedClasses.get(channelName) || [])
          addScheme(`${derived}${titleCase(methodName)}ErrorDetails`, `TType(${quote(errorDetailsName)})`);
      }
      const csMethodName = reserved(`${titleCase(methodName)}Async`);
      if (method.returns)
        methods_cs.push(`    public Task<${resultName}> ${csMethodName}(${paramsName} @params, TimeoutOptions options) => CallAsync<${resultName}>(${quote(methodName)}, @params, options);`);
      else
        methods_cs.push(`    public Task ${csMethodName}(${paramsName} @params, TimeoutOptions options) => CallAsync(${quote(methodName)}, @params, options);`);
      methods_cs.push(``);
    }

    // Upstream splits the channel into ${channelName}EventTarget, with on(), and
    // ${channelName}Channel, with the methods. In C# an event of the class is both.
    channels_cs.push(`internal class ${channelName}Channel : ${(item.extends || '') + 'Channel'}`);
    channels_cs.push(`{`);
    const body = [...events_cs, ...methods_cs];
    if (emit_cs.length) {
      body.push(`    internal override void Emit(string @event, object? @params)`);
      body.push(`    {`);
      body.push(`        switch (@event)`);
      body.push(`        {`);
      body.push(...emit_cs);
      body.push(`            default: base.Emit(@event, @params); break;`);
      body.push(`        }`);
      body.push(`    }`);
    }
    while (body[body.length - 1] === '')
      body.pop();
    channels_cs.push(...body);
    channels_cs.push(`}`);
    channels_cs.push(``);
    channels_cs.push(...cs_types);
    flushScheme(channelName);
  }

  // C# only: upstream a channel is a Proxy, the same for every type. Here the owner of a
  // channel asks for the class of its type, which it knows only by name.
  channels_cs.push(`internal partial class Channel
{
    internal static Channel Create(string type) => type switch
    {
${[...channels.keys()].map(name => `        ${quote(name)} => new ${name}Channel(),`).join('\n')}
        _ => throw new ValidationException($"Unknown channel type: {type}"),
    };
}
`);

  return channels_cs;
}

function generateValidator() {
  return [
    fileHeader('packages/protocol/src/validator.ts', ['System.Collections.Generic']),
    `internal static partial class ValidatorPrimitives`,
    `{`,
    `    private static void InitializeScheme()`,
    `    {`,
    ...schemeMethods.map(name => `        ${name}Scheme();`),
    `    }`,
    ``,
    ...validator_cs.slice(0, -1),
    `}`,
  ];
}

function generateMetainfo() {
  return [
    fileHeader('packages/isomorphic/protocolMetainfo.ts', ['System.Collections.Generic']),
    `internal class MethodMetainfo`,
    `{`,
    `    public bool? Internal { get; set; }`,
    ``,
    `    public string? Title { get; set; }`,
    ``,
    `    public string? Subtitle { get; set; }`,
    ``,
    `    public string[]? RenderParams { get; set; }`,
    ``,
    `    public bool? SlowMo { get; set; }`,
    ``,
    `    public bool? Snapshot { get; set; }`,
    ``,
    `    public bool? Pause { get; set; }`,
    ``,
    `    public bool? IsAutoWaiting { get; set; }`,
    ``,
    `    public bool? Input { get; set; }`,
    ``,
    `    public string? Group { get; set; }`,
    `}`,
    ``,
    `internal static class ProtocolMetainfo`,
    `{`,
    `    public static readonly Dictionary<string, MethodMetainfo> MethodMetainfo = new()`,
    `    {`,
    ...methodMetainfo.map(line => `        ${line}`),
    `    };`,
    ``,
    `    public static MethodMetainfo? GetMetainfo(string type, string method)`,
    `        => MethodMetainfo.TryGetValue(type + "." + method, out var metainfo) ? metainfo : null;`,
    `}`,
  ];
}

const structs_cs = generateStructs();
const channels_cs = generateChannels();
const validator_out = generateValidator();
const metainfo_cs = generateMetainfo();

function writeFile(file, lines) {
  fs.mkdirSync(outputDir, { recursive: true });
  // Every block ends with an empty line; the file ends with one newline.
  const content = lines.join('\n').replace(/\n+$/, '') + '\n';
  fs.writeFileSync(path.join(outputDir, file), content, 'utf8');
}

writeFile('Structs.cs', structs_cs);
writeFile('Channels.cs', channels_cs);
writeFile('Validator.cs', validator_out);
writeFile('ProtocolMetainfo.cs', metainfo_cs);
