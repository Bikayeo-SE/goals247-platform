#!/bin/bash
cd "$(dirname "$0")"

echo "Restructuring the projects..."

for proj in Api Application Domain Infrastructure Workers Tests; do
    if [ -d "src/MainApp.$proj" ]; then
        echo "Moving src/MainApp.$proj -> $proj"
        mv "src/MainApp.$proj" "$proj"
    fi
    if [ -f "$proj/MainApp.$proj.csproj" ]; then
        echo "Renaming $proj/MainApp.$proj.csproj -> $proj/$proj.csproj"
        mv "$proj/MainApp.$proj.csproj" "$proj/$proj.csproj"
    fi
done

if [ -d "src" ] && [ -z "$(ls -A src)" ]; then
    rmdir src
    echo "Deleted the empty src folder."
fi

if [ -f "MainApp.sln" ]; then
    echo "Updating MainApp.sln..."
    for proj in Api Application Domain Infrastructure Workers Tests; do
        sed -i '' -e "s/MainApp\.$proj\.csproj/$proj\.csproj/g" MainApp.sln
        sed -i '' -e "s/\"MainApp\.$proj\"/\"$proj\"/g" MainApp.sln
    done
fi

for proj in Api Application Domain Infrastructure Workers Tests; do
    if [ -f "$proj/$proj.csproj" ]; then
        echo "Updating references in $proj/$proj.csproj..."
        for p in Api Application Domain Infrastructure Workers Tests; do
            sed -i '' -e "s/MainApp\.$p\.csproj/$p\.csproj/g" "$proj/$proj.csproj"
        done
    fi
done

echo "Done! You can now run 'dotnet build MainApp.sln'."