---
title: Tesserae C# Component
label: Tesserae
icon: fi fi-rr-browser
description: Embed live-compiled C# Tesserae code inside documentation with code and live preview tabs.
order: 100
---

# Tesserae

You can embed interactive UI components written in C# using the **Tesserae** framework directly into your documentation. Neko will automatically compile the C# code with the [Transpose](https://www.nuget.org/packages/Transpose.Compiler) C#-to-JavaScript compiler, bundle it with the required Tesserae packages, and render a two-tab interface containing your original code and a live HTML preview.

## Usage

Create a code block and set its language to `tesserae`. Below is a full TODO sample app that demonstrates building a functional UI and using `window.localStorage` to save state.

```tesserae
using System;
using Tesserae;
using static Tesserae.UI;
using static Transpose.Core.dom;
using Transpose;

namespace Neko.Documentation
{
    public class TodoApp
    {
        public class TodoItem
        {
            public string Text { get; set; }
            public bool IsDone { get; set; }
        }

        public static void Main()
        {
            var todoList = new ObservableList<TodoItem>();
            
            // Load from Local Storage
            var savedTodos = window.localStorage.getItem("tesserae-todos");
            if (!string.IsNullOrEmpty(savedTodos))
            {
                try {
                    var parsed = Script.Write<TodoItem[]>("JSON.parse({0})", savedTodos);
                    if (parsed != null) {
                        todoList.AddRange(parsed);
                    }
                } catch {}
            }

            // Save to Local Storage whenever list changes
            todoList.Observe(_ => {
                var json = Script.Write<string>("JSON.stringify({0})", todoList.Value);
                window.localStorage.setItem("tesserae-todos", json);
            });

            var input = TextBox().SetPlaceholder("Add a new task...").Width(100.percent());
            var addButton = Button("Add").Primary();

            Action addTodo = () =>
            {
                if (!string.IsNullOrWhiteSpace(input.Text))
                {
                    todoList.Add(new TodoItem { Text = input.Text, IsDone = false });
                    input.Text = "";
                }
            };

            addButton.OnClick((s, e) => addTodo());
            input.OnKeyUp((s, e) => { if (e.key == "Enter") addTodo(); });

            var listContainer = VStack().ScrollY().MaxHeight(300.px());

            // Build UI for each item
            todoList.Observe(todos =>
            {
                listContainer.Clear();
                foreach (var todo in todos)
                {
                    var cb = CheckBox(todo.Text);
                    cb.IsChecked = todo.IsDone;
                    cb.OnChange((s, e) => {
                        todo.IsDone = cb.IsChecked;
                        // trigger save
                        var json = Script.Write<string>("JSON.stringify({0})", todoList.Value);
                        window.localStorage.setItem("tesserae-todos", json);
                    });

                    var delBtn = Button().SetIcon(UIcons.Trash).Danger().OnClick((s, e) => {
                        todoList.Remove(todo);
                    });

                    listContainer.Add(HStack().Children(cb, delBtn).JustifyContent(ItemJustify.Between).Width(100.percent()));
                }
            });

            var card = Card(
                VStack().Children(
                    TextBlock("TODO List").Medium(),
                    HStack().Children(input, addButton),
                    listContainer
                ).Gap(16.px())
            );

            MountToBody(card);
        }
    }
}
```

## Compiler version

Neko does not ship a Transpose compiler. A Transpose compiler refuses a package built by a newer one, so Neko compiles the samples with the Transpose release that built the Tesserae package in use:

1. Neko resolves the Tesserae version: the `tesserae.version` pin in `neko.yml`, or the newest release on NuGet.
2. It reads the compiler version from the build stamp in that package's `tss.dll`.
3. On first use it downloads that `Transpose.Compiler` release for the current platform from NuGet into the user's local application data folder (`~/.local/share/neko/transpose/` on Linux), and reuses it after that.

The build fails with `neko : error:` when the compiler cannot be found, downloaded or run, because every sample on the site would fail for the same reason. A compile error in one sample is shown in place of that sample's preview, and the rest of the site still builds.

The compiler needs the `dotnet` host on the `PATH`. It runs on the .NET major version it was released for, or on a newer one when that is the only one installed.

## Preview sizing

The live preview renders inside an `<iframe>`. By default the iframe uses a fixed
placeholder height, which means short samples leave empty space and tall ones
scroll. To size each preview exactly — and avoid the page reflowing once a sample
finishes rendering — run:

```bash
neko gen-tesserae-heights
```

This compiles every `tesserae` sample, measures its rendered height with a
headless browser ([snapframe](/components/snapframe)/Playwright), and bakes a
`height=` token into the fence info line:

````markdown
```tesserae chrome="macos" sample.js height=360
````

A normal `neko build` / `neko start` then reads that token and sizes the iframe
up front — no browser runs during a build, so there's no layout shift and no
browser dependency in your build pipeline. Commit the updated Markdown so the
heights ship with your docs.

The command is **incremental**: it skips any sample that already has a `height=`
token and saves each file as soon as its sample is measured, so re-running only
measures new samples and an interrupted run is resumable. Pass `--force` to
re-measure everything; samples without a token keep the placeholder height until
measured.

To re-measure just one file after editing a sample, target it directly:

```bash
neko gen-tesserae-heights --file path/to/page.md
```

A targeted run always re-measures that file's samples — there is no hash cache,
so rerun it whenever you change a sample's code.

The measurement viewport width is configurable via
[`tesserae.measureWidth`](/configuration/core/project#tesserae). The preview
stays manually resizable via the iframe's bottom-right drag handle regardless.

## Tailoring the displayed source

By default a `tesserae` block is **both compiled and displayed as-is** — write a
complete program and the reader sees exactly what runs.

Some samples can't run as-is in the sandboxed preview iframe (an `about:srcdoc`
document, where the History API and a few other browser features are
unavailable). For those, put the version to **display** inside an
`// <overwrite-sample-code>` … `// </overwrite-sample-code>` region: everything
outside it is compiled and run (and not shown), and everything inside it is shown
in the Code tab verbatim and never compiled.

```tesserae
using Tesserae;
using static Tesserae.UI;

namespace Neko.Documentation
{
    public class Demo
    {
        public static void Main()
        {
            // Compiled + run — powers the live preview.
            MountToBody(TextBlock("Running in the sandboxed preview"));
        }
    }
}
// <overwrite-sample-code>
using Tesserae;
using static Tesserae.UI;

namespace Neko.Documentation
{
    public class Demo
    {
        public static void Main()
        {
            // Shown in the Code tab — the version you'd write in a real app.
            MountToBody(TextBlock("Hello, Tesserae!"));
        }
    }
}
// </overwrite-sample-code>
```

The marker lines must sit on their own line (surrounding whitespace is fine);
matching is case-insensitive and the space after `//` is optional. Keep the
feature rare — most samples should just show what runs. The overwrite code is
never compiled, so it isn't checked; keep it a faithful, complete program.
