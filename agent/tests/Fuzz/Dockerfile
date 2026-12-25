# The fuzzer (README.md), built by scripts/fuzz.sh. Only `git fetch` and `dotnet restore` use the network. The
# instrumented copies of our code exist in this image alone.

# clang with libFuzzer, from the image that check.sh already uses for Swift (DEPENDENCIES.md).
FROM swift@sha256:d537278870c89bf370127584b7953f11885b9255b64970e681f7473a7cebfbc6 AS driver
WORKDIR /driver
# A commit's name is the hash of its content, so git can't be given another one.
RUN git init -q . \
 && git fetch -q --depth 1 https://github.com/Metalnem/libfuzzer-dotnet bd39d4e88d715ab460a929943645be2a186cde52 \
 && git checkout -q bd39d4e88d715ab460a929943645be2a186cde52
RUN --network=none clang++ -O2 -fsanitize=fuzzer libfuzzer-dotnet.cc -o libfuzzer-dotnet

# mcr.microsoft.com/dotnet/sdk:10.0.405-noble, the SDK of agent/global.json.
FROM mcr.microsoft.com/dotnet/sdk@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /src/agent
COPY agent/global.json agent/nuget.config agent/.editorconfig agent/Directory.* ./
COPY agent/src/Core/Umbrapen.Core.csproj agent/src/Core/packages.lock.json src/Core/
COPY agent/src/Session/Umbrapen.Session.csproj agent/src/Session/packages.lock.json src/Session/
COPY agent/tests/Fuzz/Umbrapen.Fuzz.csproj agent/tests/Fuzz/packages.lock.json tests/Fuzz/
RUN dotnet restore tests/Fuzz/Umbrapen.Fuzz.csproj --locked-mode
COPY docs/protocol/vectors /src/docs/protocol/vectors
COPY agent/src src
COPY agent/tests tests
# The one difference from the code that ships. The file says why.
RUN --network=none mv tests/Fuzz/LinuxOnly/HKDF.cs src/Session/Noise/
ARG CONFIGURATION=Debug
RUN --network=none dotnet build tests/Fuzz/Umbrapen.Fuzz.csproj --no-restore -c "$CONFIGURATION" -p:Optimize=true \
      -m:2 -nodeReuse:false -o /plain
# By the plain copy, because a program can't rewrite the files that it runs from.
RUN --network=none cp -r /plain /app \
 && dotnet /plain/Umbrapen.Fuzz.dll instrument /app/Umbrapen.Core.dll /app/Umbrapen.Session.dll \
 && dotnet /app/Umbrapen.Fuzz.dll seeds /seeds

FROM mcr.microsoft.com/dotnet/sdk@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60
WORKDIR /fuzz
COPY --from=driver /driver/libfuzzer-dotnet ./
COPY --from=build /app app
COPY --from=build /seeds seeds
COPY agent/tests/Fuzz/run.sh ./
# The image's own user without rights, for whoever starts it by hand.
USER 1654
ENTRYPOINT ["bash", "/fuzz/run.sh"]
