// game.js - everything that happens in the browser: drawing the board, reacting to
// clicks, and talking to the server.
//
// ASYNCHRONOUS CLIENT: we talk to the server with fetch and async/await. "await" pauses
// only our function until the answer arrives. The page itself never freezes or reloads.
//
// The browser does not decide what is legal. The server sends the list of legal moves,
// and this file only helps the player pick one of them.

// ==================== What the page remembers ====================

const COMPUTER = 1, PLAYER = 2, COMPUTER_KING = 3, PLAYER_KING = 4;   // same numbers as in Board.cs

let game = null;            // the latest GameState from the server
let selectedPath = [];      // the squares clicked so far in the current move
let waiting = false;        // true while the server is thinking, so clicks are ignored

let replaySteps = [];       // all the steps of the game being replayed
let replayIndex = 0;        // the step on the screen now
let replayTimer = null;     // the timer of "Play automatically"

// A short way to write document.getElementById.
function byId(id) {
    return document.getElementById(id);
}

// ==================== Talking to the server ====================

// Sends a request and returns the answer as a JavaScript object.
// Without a body it is a GET (asking for data). With a body it is a POST (sending data).
async function callServer(address, body) {
    showError("");
    const options = {};
    if (body !== undefined) {
        options.method = "POST";
        options.headers = { "Content-Type": "application/json" };
        options.body = JSON.stringify(body);            // object -> JSON text
    }

    let response;
    try {
        response = await fetch(address, options);
    } catch {
        throw new Error("The server is not answering. Is it still running?");
    }

    if (!response.ok) {                                 // the status is not 200-299
        // The server explains the problem in { error: "..." }. If not, show the status number.
        const problem = await response.json().catch(() => ({}));
        throw new Error(problem.error || "Something went wrong (code " + response.status + ").");
    }
    return await response.json();                       // JSON text -> object
}

function showError(message) {
    byId("error").textContent = message;
    byId("error").hidden = message === "";
}

// ==================== Moving between the three screens ====================

function showScreen(id) {
    stopAutoplay();
    for (const screen of ["startScreen", "gameScreen", "replayScreen"]) {
        byId(screen).hidden = screen !== id;
    }
}

function goToStart() {
    showScreen("startScreen");
    showError("");
    byId("myGames").hidden = true;      // the list may be out of date, so it is loaded again on demand
}

// ==================== Start screen ====================

// Builds one radio button for each row of the DifficultyLevels table.
async function loadDifficulties() {
    const levels = await callServer("/api/difficulties");
    byId("difficultyList").replaceChildren();
    for (const level of levels) {
        const radio = document.createElement("input");
        radio.type = "radio";
        radio.name = "difficulty";
        radio.value = level.id;
        radio.checked = level.id === levels[0].id;      // the first level is chosen by default

        const name = document.createElement("b");
        name.textContent = level.name;
        const description = document.createElement("small");
        description.textContent = level.description;

        const label = document.createElement("label");
        label.append(radio, name, description);
        byId("difficultyList").append(label);
    }
}

async function startGame(event) {
    event.preventDefault();             // stop the form from reloading the page
    const chosen = document.querySelector("input[name=difficulty]:checked");
    openGame(await callServer("/api/games", {
        playerName: byId("playerName").value,
        difficultyId: chosen ? Number(chosen.value) : 0
    }));
}

// Shows the saved games of the name in the text box.
async function showMyGames() {
    if (!byId("startForm").reportValidity()) return;    // the name is empty: the browser says so
    const name = byId("playerName").value;
    // encodeURIComponent makes any name safe to put inside an address.
    const games = await callServer("/api/games?player=" + encodeURIComponent(name));

    byId("myGames").hidden = false;
    byId("noGames").hidden = games.length > 0;
    byId("gamesTable").hidden = games.length === 0;
    byId("gamesBody").replaceChildren();

    for (const item of games) {
        const row = byId("gamesBody").insertRow();
        row.insertCell().textContent = new Date(item.startedAt).toLocaleString("en-GB", { dateStyle: "short", timeStyle: "short" });
        row.insertCell().textContent = item.difficulty;
        row.insertCell().textContent = item.moveCount;
        row.insertCell().textContent = resultText(item.result);

        // An unfinished game can be continued. A finished game can be replayed.
        const button = document.createElement("button");
        button.type = "button";
        if (item.result === "InProgress") {
            button.textContent = "Continue";
            button.onclick = guard(async () => openGame(await callServer("/api/games/" + item.gameId)));
        } else {
            button.textContent = "Replay";
            button.onclick = guard(() => openReplay(item.gameId));
        }
        row.insertCell().append(button);
    }
}

function resultText(result) {
    switch (result) {
        case "PlayerWon": return "You won";
        case "ComputerWon": return "Computer won";
        case "Draw": return "Draw";
        default: return "Not finished";
    }
}

// ==================== Drawing a board (used by the game and the replay) ====================

// Draws 64 squares inside "container".
//   board    - 8 rows of 8 numbers, as sent by the server
//   classFor - a function that returns extra class names for a square, such as "selected"
//   onClick  - what to do when a square is clicked (not given in the replay)
function drawBoard(container, board, classFor, onClick) {
    container.replaceChildren();
    for (let row = 0; row < 8; row++) {
        for (let col = 0; col < 8; col++) {
            const number = board[row][col];

            const square = document.createElement(onClick ? "button" : "div");
            square.className = "square " + ((row + col) % 2 === 1 ? "dark " : "") + classFor(row, col);
            square.dataset.row = row;
            square.dataset.col = col;
            if (onClick) {
                square.type = "button";
                square.disabled = (row + col) % 2 === 0;          // light squares are never used
                square.onclick = () => onClick(row, col);
                square.setAttribute("aria-label", "Row " + (row + 1) + ", column " + (col + 1) + ": " + pieceName(number));
            }

            if (number !== 0) {
                const piece = document.createElement("span");
                piece.className = "piece " + (isPlayers(number) ? "player" : "computer");
                if (number === PLAYER_KING || number === COMPUTER_KING) piece.textContent = "\u265B";   // a crown
                square.append(piece);
            }
            container.append(square);
        }
    }
}

function isPlayers(number) {
    return number === PLAYER || number === PLAYER_KING;
}

function pieceName(number) {
    return ["empty", "computer piece", "your piece", "computer king", "your king"][number];
}

// Is this square in a list of squares?
function includes(squares, row, col) {
    return squares.some(s => s.row === row && s.col === col);
}

// The class names that paint a move: every square of its path, and the captured pieces.
function moveClasses(move, pathClass, row, col) {
    if (!move) return "";
    if (includes(move.path, row, col)) return pathClass;
    if (includes(move.captured, row, col)) return "captured";
    return "";
}

// ==================== Game screen ====================

function openGame(state) {
    game = state;
    selectedPath = [];
    waiting = false;
    byId("gameTitle").textContent = game.playerName + ", level: " + game.difficulty;
    showScreen("gameScreen");
    drawGame();
}

// The legal moves that begin with the squares clicked so far.
function matchingMoves() {
    return game.legalMoves.filter(move =>
        selectedPath.every((s, i) => move.path[i].row === s.row && move.path[i].col === s.col));
}

// Redraws the game screen from what the page remembers now.
function drawGame() {
    const over = game.result !== "InProgress";
    const board = boardWithSelectedPath();

    // The squares the selected piece may go to next.
    const targets = selectedPath.length === 0 ? [] : matchingMoves().map(move => move.path[selectedPath.length]);

    drawBoard(byId("gameBoard"), board, (row, col) => {
        if (includes(selectedPath, row, col)) return "selected";
        let classes = moveClasses(game.computerMove, "computer-move", row, col);
        if (!waiting && includes(targets, row, col)) classes += " target";
        if (!waiting && selectedPath.length === 0 && game.legalMoves.some(m => includes([m.path[0]], row, col)))
            classes += " can-move";
        return classes;
    }, clickSquare);

    const pieces = board.flat();                        // one list of 64 numbers
    byId("playerCount").textContent = pieces.filter(isPlayers).length;
    byId("computerCount").textContent = pieces.filter(n => n !== 0 && !isPlayers(n)).length;

    byId("status").textContent = statusText();
    byId("resignButton").hidden = over;
    byId("resignButton").disabled = waiting;
    byId("leaveButton").disabled = waiting;
    byId("replayButton").hidden = !over;
}

function statusText() {
    if (game.result === "PlayerWon") return "You won! Well done.";
    if (game.result === "ComputerWon") return "The computer won this time.";
    if (game.result === "Draw") return "The game ended in a draw.";
    if (waiting) return "The computer is thinking...";
    if (selectedPath.length > 1) return "Keep jumping: choose the next square.";
    if (game.legalMoves[0].isCapture) return "Your turn. You must capture.";
    return "Your turn.";
}

// Shows the player's move on the board right away, before the server answers.
// The server still checks the move. This is only a picture.
function boardWithSelectedPath() {
    const board = game.board.map(row => [...row]);      // a copy, so game.board does not change
    if (selectedPath.length < 2) return board;

    const start = selectedPath[0];
    const end = selectedPath[selectedPath.length - 1];
    let number = board[start.row][start.col];
    board[start.row][start.col] = 0;

    // In a jump, the captured piece stands exactly between two squares of the path.
    for (let i = 1; i < selectedPath.length; i++) {
        const a = selectedPath[i - 1], b = selectedPath[i];
        if (Math.abs(a.row - b.row) === 2) board[(a.row + b.row) / 2][(a.col + b.col) / 2] = 0;
    }
    if (end.row === 0) number = PLAYER_KING;            // reached the top row
    board[end.row][end.col] = number;
    return board;
}

// Runs on every click on a dark square.
async function clickSquare(row, col) {
    if (waiting || game.result !== "InProgress") return;
    const square = { row, col };

    // 1. A square the selected piece may go to: add it to the path.
    const next = matchingMoves().filter(move => {
        const step = move.path[selectedPath.length];
        return selectedPath.length > 0 && step && step.row === row && step.col === col;
    });
    if (next.length > 0) {
        selectedPath.push(square);
        // Is the whole move complete, or is there another jump to choose?
        if (next[0].path.length === selectedPath.length) await sendMove();
        else drawGame();
        return;
    }

    // 2. One of the player's pieces that may move: select it instead.
    //    Clicking anywhere else cancels the selection.
    const canMove = game.legalMoves.some(move => includes([move.path[0]], row, col));
    selectedPath = canMove ? [square] : [];
    drawGame();

    // 3. Explain why a piece cannot be chosen.
    if (!canMove && isPlayers(game.board[row][col])) {
        byId("status").textContent = game.legalMoves[0].isCapture
            ? "You must capture. Choose one of the marked pieces."
            : "This piece has no free square to move to.";
    }
}

// Sends the finished move to the server and shows the computer's answer.
async function sendMove() {
    waiting = true;
    game.computerMove = null;           // the previous highlight is no longer the last move
    drawGame();
    try {
        // Promise.all waits for both: the answer, and at least half a second.
        // Without the short pause the computer's move would appear too fast to follow.
        const [state] = await Promise.all([
            callServer("/api/moves", { gameId: game.gameId, path: selectedPath }),
            new Promise(done => setTimeout(done, 500))
        ]);
        game = state;
    } catch (error) {
        showError(error.message);       // the board returns to how it was before the move
    }
    selectedPath = [];
    waiting = false;
    drawGame();
}

async function resign() {
    game = await callServer("/api/games/" + game.gameId + "/resign", {});
    selectedPath = [];
    drawGame();
}

// ==================== Step-by-step replay ====================

async function openReplay(gameId) {
    replaySteps = await callServer("/api/games/" + gameId + "/history");
    showScreen("replayScreen");
    showStep(0);
}

// Shows one step: its board, and the move that led to it.
function showStep(index) {
    replayIndex = Math.max(0, Math.min(index, replaySteps.length - 1));     // stay inside the list
    const step = replaySteps[replayIndex];
    const pathClass = step.playedBy === "Computer" ? "computer-move" : "player-move";

    drawBoard(byId("replayBoard"), step.board, (row, col) => moveClasses(step.move, pathClass, row, col));

    const last = replaySteps.length - 1;
    let text = "Opening position. " + last + " moves were played.";
    if (step.move) {
        text = "Move " + step.moveNumber + " of " + last + ": " + (step.playedBy === "Computer" ? "computer" : "you");
        if (step.move.isCapture) text += ", captured " + step.move.captured.length;
    }
    byId("replayText").textContent = text;

    byId("firstButton").disabled = byId("previousButton").disabled = replayIndex === 0;
    byId("nextButton").disabled = byId("lastButton").disabled = replayIndex === last;
    if (replayIndex === last) stopAutoplay();
}

// Starts or stops moving forward by itself, one step per second.
function toggleAutoplay() {
    if (replayTimer !== null) {
        stopAutoplay();
        return;
    }
    if (replayIndex === replaySteps.length - 1) showStep(0);        // at the end: start over
    if (replaySteps.length === 1) return;                           // no moves to show
    replayTimer = setInterval(() => showStep(replayIndex + 1), 1000);
    byId("playButton").textContent = "Pause";
}

function stopAutoplay() {
    clearInterval(replayTimer);
    replayTimer = null;
    byId("playButton").textContent = "Play automatically";
}

// ==================== Connecting the buttons ====================

// Wraps a function so that if it fails, the message appears on the page.
function guard(action) {
    return async (event) => {
        try {
            await action(event);
        } catch (error) {
            showError(error.message);
        }
    };
}

byId("startForm").onsubmit = guard(startGame);
byId("myGamesButton").onclick = guard(showMyGames);
byId("resignButton").onclick = guard(resign);
byId("replayButton").onclick = guard(() => openReplay(game.gameId));
byId("leaveButton").onclick = goToStart;
byId("leaveReplayButton").onclick = goToStart;
byId("firstButton").onclick = () => showStep(0);
byId("previousButton").onclick = () => showStep(replayIndex - 1);
byId("nextButton").onclick = () => showStep(replayIndex + 1);
byId("lastButton").onclick = () => showStep(replaySteps.length - 1);
byId("playButton").onclick = toggleAutoplay;

// The first thing that runs when the page opens.
guard(loadDifficulties)();
